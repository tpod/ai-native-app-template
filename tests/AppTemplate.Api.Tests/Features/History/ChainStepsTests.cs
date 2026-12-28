using System.Text.Json;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary>What a chain set off that is not a change: handlers that have not finished, and planned runs.</summary>
public sealed class ChainStepsTests : ScheduleTestBase
{
    private const string Handler = "note-flaky";

    private FlakyNoteHandler Flaky => Factory.Services.GetRequiredService<FlakyNoteHandler>();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddEventHandler<FlakyNoteHandler>(ServiceLifetime.Singleton);
        services.AddEventHandler<GroupedCopyHandler>(ServiceLifetime.Singleton);
        services.AddEventHandler<FailingGroupedHandler>(ServiceLifetime.Singleton);
        services.AddEventPublisher<RecordingPublisher>(ServiceLifetime.Singleton);
    }

    /// <summary>Fails for a record that viewers may read, although they may not read the outbox.</summary>
    [Subscriber("grouped-failing")]
    private sealed class FailingGroupedHandler : IDomainEventHandler<GroupedNoteCreated>
    {
        public Task Handle(GroupedNoteCreated domainEvent, CancellationToken ct) => throw new InvalidOperationException($"Failed on {domainEvent.Text}");
    }

    [Fact]
    public async Task Handler_NotDeliveredYet_IsWorking()
    {
        await CreateNote();

        var step = HandlerOf(await FirstChange()).ShouldNotBeNull();

        StateOf(step).ShouldBe("working");
        step.GetProperty("hidden").GetBoolean().ShouldBeFalse();
        step.GetProperty("nextAttemptAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Handler_Failed_IsRetrying()
    {
        Flaky.FailTimes = 1;
        await CreateNote();
        await DrainOutboxAsync();

        var step = HandlerOf(await FirstChange()).ShouldNotBeNull();

        StateOf(step).ShouldBe("retrying");
        step.GetProperty("nextAttemptAt").GetDateTimeOffset().ShouldBe(Now.AddSeconds(10));
        step.GetProperty("error").GetString().ShouldNotBeNull().ShouldContain("flaky handler failed on purpose");
    }

    [Fact]
    public async Task Handler_FailedTenTimes_GaveUp()
    {
        Flaky.FailCreated = true;
        await CreateNote();
        for (var i = 0; i < 10; i++)
        {
            await DrainOutboxAsync();
            Factory.Time.Advance(TimeSpan.FromHours(1));
        }

        var step = HandlerOf(await FirstChange()).ShouldNotBeNull();

        StateOf(step).ShouldBe("gave_up");
        step.GetProperty("nextAttemptAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Handler_Done_IsNoStep()
    {
        await CreateNote();
        await DrainOutboxAsync();

        StepsOf(await FirstChange()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Publisher_Pending_IsNoStep()
    {
        await CreateNote();

        var steps = StepsOf(await FirstChange());

        (await WithDb(db => db.OutboxDeliveries.CountAsync(d => d.Subscriber == "publisher:note-bus", Ct))).ShouldBe(1);
        steps.ShouldNotBeEmpty();
        steps.ShouldAllBe(s => s.GetProperty("name").GetString() != "note-bus");
    }

    [Fact]
    public async Task Run_Planned_HangsOnThePlanningChange()
    {
        await Plan(new { subjectId = await CreateNote() });
        var run = await OnlyRun();

        var step = RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull();

        StateOf(step).ShouldBe("planned");
        step.GetProperty("name").GetString().ShouldBe("stamp");
        step.GetProperty("action").GetString().ShouldBe("fixture_stamp_planned_note");
        step.GetProperty("runId").GetGuid().ShouldBe(run.Id);
        step.GetProperty("dueAt").GetDateTimeOffset().ShouldBe(run.DueAt);
        step.GetProperty("dueRule").GetString().ShouldBe(run.DueRule);
        step.GetProperty("why").GetString().ShouldBe("Nobody stamped the note");
        step.GetProperty("nextAttemptAt").ValueKind.ShouldBe(JsonValueKind.Null);
        step.GetProperty("endedBy").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Run_FailedOnce_SaysWhenItIsTriedAgain()
    {
        await PlanAndWait("act_throw");
        (await RunScheduledAsync()).ShouldBe(1);

        var step = RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull();

        StateOf(step).ShouldBe("planned");
        step.GetProperty("nextAttemptAt").GetDateTimeOffset().ShouldBe(Now.AddSeconds(10));
    }

    [Fact]
    public async Task Run_PausedAndResumed_HasTheNewDate()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, onPause = "move_date" });
        var due = (await OnlyRun()).DueAt;
        var record = new { subjectType = "Note", subjectId = id };

        (await PreviewAndExecute("pause_schedule", record)).execute.ShouldSucceed();
        var paused = RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull();
        Factory.Time.Advance(TimeSpan.FromHours(1));
        (await PreviewAndExecute("resume_schedule", record)).execute.ShouldSucceed();
        var resumed = RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull();

        StateOf(paused).ShouldBe("paused");
        StateOf(resumed).ShouldBe("planned");
        resumed.GetProperty("dueAt").GetDateTimeOffset().ShouldBe(due.AddHours(1));
    }

    [Fact]
    public async Task Run_NeedsAttention_HangsOnThatEntry()
    {
        await Plan(new { subjectId = await CreateNote(), noteId = Guid.NewGuid() });
        Factory.Time.Advance(TimeSpan.FromDays(1));
        await RunScheduledAsync();

        var planning = RunOf(await ChangeWith("schedule.run_planned"));
        var step = RunOf(await ChangeWith("schedule.run_needs_attention")).ShouldNotBeNull();

        planning.ShouldBeNull();
        StateOf(step).ShouldBe("needs_attention");
        step.GetProperty("errorCode").GetString().ShouldBe("note.not_found");
        step.GetProperty("error").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Run_CalledOffInAnotherChain_NamesWho()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Unplan(id);
        var ending = (await History("schedule.run_cancelled")).ShouldHaveSingleItem();

        var step = RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull();

        StateOf(step).ShouldBe("called_off");
        step.GetProperty("name").GetString().ShouldBe("stamp");
        ShouldEndWith(step, ending);
        step.GetProperty("endedBy").GetProperty("userId").GetGuid().ShouldBe(Factory.AdminId);
        step.GetProperty("endedBy").GetProperty("userName").GetString().ShouldNotBeNullOrEmpty();
        step.GetProperty("endedBy").GetProperty("agentName").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Run_MovedTwice_NamesTheFirstMove()
    {
        await Plan(new { subjectId = await CreateNote() });
        await Move(5);
        await Move(9);
        var moves = await History("schedule.run_moved");
        moves.Count.ShouldBe(2);

        var first = RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull();
        var second = RunOf(await ChangeOf(moves[0])).ShouldNotBeNull();
        var third = RunOf(await ChangeOf(moves[1])).ShouldNotBeNull();

        StateOf(first).ShouldBe("moved");
        ShouldEndWith(first, moves[0]);
        StateOf(second).ShouldBe("moved");
        ShouldEndWith(second, moves[1]);
        StateOf(third).ShouldBe("planned");
        third.GetProperty("dueAt").GetDateTimeOffset().ShouldBe((await OnlyRun()).DueAt);
    }

    [Fact]
    public async Task Run_MovedWithinTheChain_ShowsOnce()
    {
        await Plan(new { subjectId = await CreateNote() });
        await Move(5);
        var planning = (await History("schedule.run_planned")).ShouldHaveSingleItem();
        var move = (await History("schedule.run_moved")).ShouldHaveSingleItem();
        await JoinChain(move, planning);

        var changes = await Changes(planning.CorrelationId!.Value);

        changes.Count.ShouldBe(2);
        RunOf(changes[0]).ShouldBeNull();
        StateOf(RunOf(changes[1]).ShouldNotBeNull()).ShouldBe("planned");
    }

    [Fact]
    public async Task Run_CalledOffAndItsRowDeleted_IsStillCalledOff()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Unplan(id);
        ChangeDb(db => db.ScheduledRuns.ExecuteDelete());

        var step = RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull();

        StateOf(step).ShouldBe("called_off");
        ShouldEndWith(step, (await History("schedule.run_cancelled")).ShouldHaveSingleItem());
    }

    [Fact]
    public async Task Run_MadeAChange_IsNoStep()
    {
        await PlanAndWait("stamp");
        (await RunScheduledAsync()).ShouldBe(1);
        var planning = (await History("schedule.run_planned")).ShouldHaveSingleItem();

        var changes = await Changes(planning.CorrelationId!.Value);

        changes.Count.ShouldBe(2);
        changes.ShouldAllBe(c => RunOf(c) == null);
    }

    [Fact]
    public async Task Run_ChangedNothing_IsDone()
    {
        await PlanAndWait("act_nothing");
        (await RunScheduledAsync()).ShouldBe(1);

        StateOf(RunOf(await ChangeWith("schedule.run_planned")).ShouldNotBeNull()).ShouldBe("done");
    }

    [Fact]
    public async Task Step_OfAHiddenChange_SaysOnlyKindAndState()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Factory.Services.GetRequiredService<TestAccessGroups>().Set(bob, "team:b");
        var (p, e) = await PreviewAndExecute("fixture_create_grouped_note", new { text = GroupedCopyHandler.Prefix + "team:b", group = "team:a" });
        e.ShouldSucceed();
        await DrainOutboxAsync();
        var id = IdFromChanges(p, "GroupedNote");
        await Plan(new { subjectId = id, subjectType = "GroupedNote" });
        var start = (await History())[0];
        await JoinChain((await History("schedule.run_planned")).ShouldHaveSingleItem(), start);

        SignInAs(bob);
        var changes = await Changes(start.CorrelationId!.Value);

        changes.Count.ShouldBe(3);
        changes[2].GetProperty("hidden").GetBoolean().ShouldBeTrue();
        var step = StepsOf(changes[2]).ShouldHaveSingleItem();
        var given = step.EnumerateObject().Where(f => f.Value.ValueKind != JsonValueKind.Null).Select(f => f.Name);
        given.ShouldBe(["kind", "state", "hidden"], ignoreOrder: true);
        (step.GetProperty("kind").GetString(), StateOf(step), step.GetProperty("hidden").GetBoolean()).ShouldBe(("run", "planned", true));
    }

    [Fact]
    public async Task Handler_FailedAndReaderWithoutOutbox_ShowsTheStepWithoutItsError()
    {
        await CreateNote(GroupedCopyHandler.Prefix + "team:a");
        await DrainOutboxAsync();
        var viewer = Factory.CreateUser("victor", Role.Viewer);
        Factory.Services.GetRequiredService<TestAccessGroups>().Set(viewer, "team:a");
        SignInAs(viewer);

        var step = StepsOf(await ChangeWith("grouped_note.created")).Single(s => s.GetProperty("name").GetString() == "grouped-failing");

        StateOf(step).ShouldBe("retrying");
        step.GetProperty("hidden").GetBoolean().ShouldBeFalse();
        step.GetProperty("error").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Limit_WithoutPermissions_HidesWhyAndErrors()
    {
        var nobody = new CurrentUser(UserId.From(Guid.NewGuid()), new HashSet<Role>(), AppScopes.All);

        ChainSteps.Limit(RunStep, nobody).ShouldBe(RunStep with { Why = null, Error = null });
        ChainSteps.Limit(HandlerStep, nobody).ShouldBe(HandlerStep with { Error = null });
    }

    [Fact]
    public void Limit_TheSystem_HidesNothing()
    {
        ChainSteps.Limit(RunStep, null).ShouldBe(RunStep);
        ChainSteps.Limit(HandlerStep, null).ShouldBe(HandlerStep);
    }

    private static ChainStepDto RunStep { get; } = new(
        ChainStepKind.Run, ChainStepState.NeedsAttention, false, "stamp", "fixture_stamp_planned_note", Guid.NewGuid(), DateTimeOffset.UnixEpoch, "a chosen moment",
        null, "Nobody stamped the note", "note.locked", "The note is locked.", null);

    private static ChainStepDto HandlerStep { get; } = new(
        ChainStepKind.Handler, ChainStepState.GaveUp, false, Handler, null, null, null, null, null, null, null, "boom", null);

    private static string? StateOf(JsonElement step) => step.GetProperty("state").GetString();

    private static List<JsonElement> StepsOf(JsonElement change) => [.. change.GetProperty("steps").EnumerateArray()];

    private static JsonElement? HandlerOf(JsonElement change)
        => StepsOf(change).Where(s => s.GetProperty("kind").GetString() == "handler" && s.GetProperty("name").GetString() == Handler)
            .Select(s => (JsonElement?)s).SingleOrDefault();

    private static JsonElement? RunOf(JsonElement change)
        => StepsOf(change).Where(s => s.GetProperty("kind").GetString() == "run").Select(s => (JsonElement?)s).SingleOrDefault();

    private static void ShouldEndWith(JsonElement step, HistoryEntry ending)
    {
        var endedBy = step.GetProperty("endedBy");
        endedBy.GetProperty("correlationId").GetGuid().ShouldBe(ending.CorrelationId!.Value);
        endedBy.GetProperty("executionId").GetGuid().ShouldBe(ending.ExecutionId);
        endedBy.GetProperty("occurredAt").GetDateTimeOffset().ShouldBe(ending.OccurredAt);
    }

    private async Task Unplan(string id) => (await PreviewAndExecute("fixture_unplan_note", new { subjectId = id })).execute.ShouldSucceed();

    private async Task Move(int days)
        => (await PreviewAndExecuteLater("move_scheduled_run", new { runId = (await OnlyRun()).Id, dueAt = Now.AddDays(days) })).execute.ShouldSucceed();

    /// <summary>Test setup: <paramref name="entry"/> looks like it was set off by <paramref name="cause"/>.</summary>
    private Task JoinChain(HistoryEntry entry, HistoryEntry cause)
        => WithDb(db => db.History.Where(h => h.Id == entry.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(h => h.CorrelationId, cause.CorrelationId).SetProperty(h => h.CausationId, cause.Id), Ct));

    private async Task<JsonElement> FirstChange() => await ChangeOf((await History())[0]);

    private async Task<JsonElement> ChangeWith(string eventType) => await ChangeOf((await History(eventType)).ShouldHaveSingleItem());

    private async Task<JsonElement> ChangeOf(HistoryEntry entry)
        => (await Changes(entry.CorrelationId!.Value)).Single(c => c.GetProperty("executionId").GetGuid() == entry.ExecutionId);

    private async Task<List<JsonElement>> Changes(Guid chain)
    {
        var q = await Query("get_history_chain", new { correlationId = chain });
        q.ShouldSucceed();
        return [.. q.Body.GetProperty("changes").EnumerateArray()];
    }
}
