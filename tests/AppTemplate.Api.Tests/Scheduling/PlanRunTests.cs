using System.Net;
using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Http;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

public sealed class PlanRunTests : ScheduleTestBase
{
    private static readonly DateTimeOffset Later = new(2026, 2, 1, 9, 0, 0, TimeSpan.FromHours(2));

    private readonly CapturingLoggerProvider _logs = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<ILoggerProvider>(_logs);
    }

    [Fact]
    public async Task Execute_Plan_StoresRunWithTheChange()
    {
        var id = await CreateNote();

        var (_, e) = await PreviewAndExecute("fixture_plan_note", new { subjectId = id, due = "at", at = Later });

        e.ShouldSucceed();
        var run = (await Runs()).ShouldHaveSingleItem();
        run.State.ShouldBe(RunState.Planned);
        (run.SubjectType, run.SubjectId, run.Purpose).ShouldBe(("Note", id, "stamp"));
        run.DueAt.ShouldBe(Later);
        run.DueAt.Offset.ShouldBe(TimeSpan.Zero);
        run.ReadyAt.ShouldBe(run.DueAt);
        run.DueRule.ShouldBe("a chosen moment");
        JsonDocument.Parse(run.Input).RootElement.GetProperty("text").GetString().ShouldBe("stamped");
        var row = (await History("schedule.run_planned")).ShouldHaveSingleItem();
        run.PlannedByHistoryId.ShouldBe(row.Id);
        (row.AggregateType, row.AggregateId, row.AggregateVersion).ShouldBe(("Note", id, 2));
        row.Payload.ShouldNotContain("stamped");
        row.Payload.ShouldNotContain("Nobody stamped");
    }

    [Fact]
    public async Task Preview_Plan_SavesNothingAndWithholdsTheInput()
    {
        var id = await CreateNote();

        var p = await Preview("fixture_plan_note", new { subjectId = id });

        p.ShouldSucceed();
        (await Runs()).ShouldBeEmpty();
        ChangeOf(p, "input").GetProperty("after").GetString().ShouldBe("withheld");
        ChangeOf(p, "why").GetProperty("after").GetString().ShouldBe("Nobody stamped the note");
        p.Body.ToString().ShouldNotContain("stamped\"");
        var fields = p.Body.GetProperty("changes").EnumerateArray().Select(c => c.GetProperty("field").GetString()).ToList();
        fields.Count.ShouldBeGreaterThan(5);
        fields.ShouldNotContain("readyAt");
        fields.ShouldNotContain("attempts");
        fields.ShouldNotContain("openKey");
    }

    [Fact]
    public async Task Execute_StaleToken_PlansNothing()
    {
        var id = await CreateNote();
        var p = await Preview("fixture_plan_note", new { subjectId = id });
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "other" })).execute.ShouldSucceed();

        (await Execute("fixture_plan_note", new { subjectId = id }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);

        (await Runs()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("at", "a chosen moment")]
    [InlineData("after", "24 hours after saving")]
    [InlineData("when_saved", "the deadline of the note")]
    [InlineData("local", "2026-02-01 at 09:00, Europe/London")]
    public async Task ExecuteLater_EachFormOfDue_Succeeds(string due, string rule)
    {
        var id = await CreateNote();

        var (p, e) = await PreviewAndExecuteLater("fixture_plan_note", new { subjectId = id, due, at = Later, zone = "Europe/London" });

        e.ShouldSucceed();
        var run = (await Runs()).ShouldHaveSingleItem();
        run.DueRule.ShouldBe(rule);
        var follows = due is "after" or "when_saved";
        run.DueAt.ShouldBe(follows ? Now.AddDays(1) : due == "at" ? Later : new DateTimeOffset(2026, 2, 1, 9, 0, 0, TimeSpan.Zero));
        (run.LocalTime, run.TimeZone).ShouldBe(due == "local" ? (new TimeOnly(9, 0), "Europe/London") : (null, null));
        var shown = ChangeOf(p, "dueAt").GetProperty("after").GetString().ShouldNotBeNull();
        (shown == "when saved").ShouldBe(follows);
        var payload = p.Body.GetProperty("sideEffects").EnumerateArray().Single().GetProperty("payload");
        payload.GetProperty("dueRule").GetString().ShouldBe(rule);
        (payload.GetProperty("dueAt").ValueKind == JsonValueKind.Null).ShouldBe(follows);
    }

    [Fact]
    public async Task Execute_LocalWithoutZone_UsesTheAppsZone()
    {
        var id = await CreateNote();

        await Plan(new { subjectId = id, due = "local", at = Later });

        (await Runs()).ShouldHaveSingleItem().TimeZone.ShouldBe("Europe/London");
    }

    [Fact]
    public async Task Execute_SamePurposeAgain_MovesTheOpenRun()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, due = "at", at = Later });
        var first = (await Runs()).Single();

        await Plan(new { subjectId = id, due = "at", at = Later.AddDays(1) });

        var run = (await Runs()).ShouldHaveSingleItem();
        run.Id.ShouldBe(first.Id);
        run.DueAt.ShouldBe(Later.AddDays(1));
        run.PlannedByHistoryId.ShouldBe((await History("schedule.run_moved")).ShouldHaveSingleItem().Id);
    }

    [Fact]
    public async Task Execute_OtherPurpose_PlansAnotherRun()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });

        await Plan(new { subjectId = id, purpose = "second" });

        (await Runs()).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Execute_IdenticalPlan_ChangesNothing()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, due = "at", at = Later });

        var (p, e) = await PreviewAndExecuteLater("fixture_plan_note", new { subjectId = id, due = "at", at = Later });

        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("sideEffects").GetArrayLength().ShouldBe(0);
        e.ShouldSucceed();
        e.Body.GetProperty("result").GetProperty("version").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Execute_Cancel_EndsTheRunAndMakesRoomForTheNext()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Plan(new { subjectId = id, purpose = "second" });

        var (p, e) = await PreviewAndExecuteLater("fixture_unplan_note", new { subjectId = id, purpose = "stamp" });

        e.ShouldSucceed();
        ChangeOf(p, "state").GetProperty("after").GetString().ShouldBe("Cancelled");
        var runs = await Runs();
        runs.Select(r => r.State).ShouldBe([RunState.Cancelled, RunState.Planned]);
        runs[0].CompletedAt.ShouldBe(Now);
        (await History("schedule.run_cancelled")).ShouldHaveSingleItem();
        await Plan(new { subjectId = id });
        (await Runs()).Count.ShouldBe(3);
    }

    [Fact]
    public async Task Execute_CancelWithoutRuns_ChangesNothing()
    {
        var id = await CreateNote();

        var (p, _) = await PreviewAndExecute("fixture_unplan_note", new { subjectId = id });

        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Theory]
    [InlineData("invalid", "Text (NotEmptyValidator)")]
    [InlineData("not_schedulable", "[Schedulable(1)]")]
    [InlineData("undeclared_group", "'undeclared' is not declared")]
    [InlineData("bad_purpose", "must match")]
    public async Task Preview_WrongPlan_FailsAndTheLogSaysWhy(string plan, string message)
    {
        var id = await CreateNote();

        (await Preview("fixture_plan_note", new { subjectId = id, plan })).ShouldFailWith("internal.unexpected", HttpStatusCode.InternalServerError);

        (await Runs()).ShouldBeEmpty();
        _logs.Entries.ShouldContain(l => l.Exception is InvalidOperationException && l.Exception.Message.Contains(message));
    }

    [Fact]
    public async Task Execute_DeleteSubject_CancelsItsOpenRuns()
    {
        var note = await CreateNote();
        var id = await CreateGroupedNote();
        await Plan(new { subjectId = id, subjectType = "GroupedNote", noteId = note });
        await Plan(new { subjectId = note });

        var (_, e) = await PreviewAndExecuteLater("fixture_delete_grouped_note", new { noteId = id });

        e.ShouldSucceed();
        (await Runs()).Select(r => (r.SubjectType, r.State)).ShouldBe([("GroupedNote", RunState.Cancelled), ("Note", RunState.Planned)]);
        (await History("schedule.run_cancelled")).ShouldHaveSingleItem().AggregateId.ShouldBe(id);
    }
}
