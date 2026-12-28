using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Http;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>A run that does not succeed tries again, waits or ends with a person seeing it.</summary>
public sealed class RunFailureTests : ScheduleTestBase
{
    private readonly BeforeNextSave _otherWriter = new();
    private readonly CapturingLoggerProvider _logs = new();

    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Interceptors.Add(_otherWriter);
        return factory;
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<ILoggerProvider>(_logs);
    }

    [Fact]
    public async Task Run_Throws_RetriesWithBackoff()
    {
        await PlanAndWait("act_throw");
        var dueAt = (await OnlyRun()).DueAt;

        (await RunScheduledAsync()).ShouldBe(1);

        var run = await OnlyRun();
        (run.State, run.Failures, run.DueAt).ShouldBe((RunState.Planned, 1, dueAt));
        run.ReadyAt.ShouldBe(Now.AddSeconds(10));
        Factory.Time.Advance(TimeSpan.FromSeconds(10));
        await RunScheduledAsync();
        run = await OnlyRun();
        run.ReadyAt.ShouldBe(Now.AddSeconds(20));
        run.DueAt.ShouldBe(dueAt);
    }

    [Fact]
    public async Task Run_ThrowsWithInputInTheMessage_StoresOnlyTheType()
    {
        await PlanAndWait("act_throw");

        await RunScheduledAsync();

        var run = await OnlyRun();
        run.LastError.ShouldBe(nameof(InvalidOperationException));
        run.LastErrorCode.ShouldBe("internal.unexpected");
        _logs.Entries.ShouldContain(l => l.Exception is InvalidOperationException && l.Exception.Message == ActOnNote.ExceptionText);
    }

    [Fact]
    public async Task Run_TenthFailure_NeedsAttention()
    {
        var id = await PlanAndWait("act_throw");
        for (var i = 0; i < 9; i++)
        {
            (await RunScheduledAsync()).ShouldBe(1);
            Factory.Time.Advance(TimeSpan.FromHours(1));
        }

        (await OnlyRun()).State.ShouldBe(RunState.Planned);
        await RunScheduledAsync();

        var run = await OnlyRun();
        (run.State, run.LastError, run.LastErrorCode).ShouldBe((RunState.NeedsAttention, nameof(InvalidOperationException), "internal.unexpected"));
        run.OpenKey.ShouldNotBeNull();
        var row = (await History("schedule.run_needs_attention")).ShouldHaveSingleItem();
        (row.AggregateType, row.AggregateId).ShouldBe(("Note", id));
        (row.CauseKind, row.CauseReference, row.CausationId).ShouldBe((Cause.KindSchedule, run.Id.ToString(), run.PlannedByHistoryId));
        row.Payload.ShouldContain("internal.unexpected");
        Factory.Time.Advance(TimeSpan.FromDays(1));
        (await RunScheduledAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Run_WorkerCrashesTenTimes_NeedsAttention()
    {
        await PlanAndWait("act_nothing");
        for (var i = 0; i < 11; i++)
        {
            await using var scope = Factory.Services.CreateAsyncScope();
            (await scope.ServiceProvider.GetRequiredService<ScheduledRunStore>().ClaimAsync("test", 10, 10, Now, Now.AddSeconds(60), Ct)).Count.ShouldBe(1);
            Factory.Time.Advance(TimeSpan.FromSeconds(61));
        }

        await RunScheduledAsync();

        (await OnlyRun()).State.ShouldBe(RunState.NeedsAttention);
    }

    [Fact]
    public async Task Run_ConcurrentWrite_RetriesAndSucceeds()
    {
        var id = await PlanAndWait("stamp");
        _otherWriter.Run(() => ChangeDb(db => db.Database.ExecuteSql($"UPDATE Notes SET Version = Version + 1")));

        await RunScheduledAsync();

        _otherWriter.HasRun.ShouldBeTrue();
        var run = await OnlyRun();
        (run.State, run.LastErrorCode).ShouldBe((RunState.Planned, "preview.stale"));
        Factory.Time.Advance(TimeSpan.FromSeconds(10));
        await RunScheduledAsync();
        run = await OnlyRun();
        (run.State, run.LastErrorCode).ShouldBe((RunState.Done, null));
        (await History("note.edited")).ShouldHaveSingleItem().AggregateId.ShouldBe(id);
    }

    [Fact]
    public async Task Run_HardRuleWithRetryAfter_WaitsWithoutFailure()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 2, 5, 0, 0, 0, TimeSpan.Zero));
        await PlanAndWait("seal");

        await RunScheduledAsync();

        var run = await OnlyRun();
        (run.State, run.Failures, run.LastErrorCode).ShouldBe((RunState.Planned, 0, "rule.blocked"));
        run.ReadyAt.ShouldBe(NoteRules.FebruaryFreeze.ValidTo.ShouldNotBeNull());
        Factory.Time.SetUtcNow(run.ReadyAt);
        await RunScheduledAsync();
        (await OnlyRun()).State.ShouldBe(RunState.Done);
    }

    [Fact]
    public async Task Run_SoftRuleWithRetryAfter_WaitsWithoutFailure()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 4, 10, 0, 0, 0, TimeSpan.Zero));
        await PlanAndWait("sign");

        await RunScheduledAsync();

        var run = await OnlyRun();
        (run.State, run.Failures, run.LastErrorCode).ShouldBe((RunState.Planned, 0, "rule.acknowledgement_required"));
        run.ReadyAt.ShouldBe(NoteRules.AprilPause.ValidTo.ShouldNotBeNull());
    }

    [Fact]
    public async Task Run_SoftRule_IsNeverOverridden()
    {
        await PlanAndWait("sign", text: new string('x', NoteRules.LongNoteLength + 1));

        await RunScheduledAsync();

        var run = await OnlyRun();
        (run.State, run.LastErrorCode).ShouldBe((RunState.NeedsAttention, "rule.acknowledgement_required"));
        (await WithDb(db => db.RuleOverrides.CountAsync(Ct))).ShouldBe(0);
        (await History("note.locked")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_RuleWaitBeyond30DaysAfterDue_NeedsAttention()
    {
        // Due on 29 January and frozen until 1 March: 31 days.
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 1, 28, 0, 0, 0, TimeSpan.Zero));
        await PlanAndWait("seal");
        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 2, 2, 0, 0, 0, TimeSpan.Zero));

        await RunScheduledAsync();

        (await OnlyRun()).State.ShouldBe(RunState.NeedsAttention);
    }

    [Fact]
    public async Task Run_DomainError_NeedsAttentionAtOnce()
    {
        var id = await PlanAndWait("stamp");
        (await PreviewAndExecute("fixture_lock_note", new { noteId = id })).execute.ShouldSucceed();

        await RunScheduledAsync();

        var run = await OnlyRun();
        (run.State, run.LastErrorCode).ShouldBe((RunState.NeedsAttention, "note.locked"));
        run.LastError.ShouldNotBeNull().ShouldContain("is locked");
        var row = (await History("schedule.run_needs_attention")).ShouldHaveSingleItem();
        row.Payload.ShouldContain("note.locked");
        row.Payload.ShouldNotContain("is locked");
    }

    [Fact]
    public async Task Run_InputInvalidByNow_NeedsAttention()
    {
        await PlanAndWait("stamp");
        ChangeDb(db => db.Database.ExecuteSql($"UPDATE ScheduledRuns SET Input = replace(Input, 'stamped', ' ')"));

        await RunScheduledAsync();

        var run = await OnlyRun();
        (run.State, run.LastErrorCode).ShouldBe((RunState.NeedsAttention, "validation.failed"));
    }

    [Fact]
    public async Task Flag_RunMovedAfterTheFailure_LeavesTheNewPlan()
    {
        var id = await PlanAndWait("stamp");
        (await PreviewAndExecute("fixture_lock_note", new { noteId = id })).execute.ShouldSucceed();
        var later = Now.AddDays(3);

        // The only save of this round is the one that flags the run.
        _otherWriter.Run(() => ChangeDb(db =>
        {
            db.ScheduledRuns.Single().Move(later, "moved");
            db.SaveChanges();
        }));
        await RunScheduledAsync();

        _otherWriter.HasRun.ShouldBeTrue();
        var run = await OnlyRun();
        (run.State, run.DueAt, run.ReadyAt).ShouldBe((RunState.Planned, later, later));
        (await History("schedule.run_needs_attention")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_FlagFails_TriesAgainAfterAnHour()
    {
        // The subject is gone without its runs, which no action does, so no record can raise the event.
        await PlanAndWait("stamp");
        ChangeDb(db => db.Database.ExecuteSql($"DELETE FROM Notes"));

        await RunScheduledAsync();

        var run = await OnlyRun();
        (run.State, run.ReadyAt, run.LastErrorCode).ShouldBe((RunState.Planned, Now.AddHours(1), "note.not_found"));
        _logs.Entries.ShouldContain(l => l.Level == LogLevel.Error && l.Message.Contains(run.Id.ToString()));
    }

    /// <summary>A note with a run planned after 24 hours, and the clock at its date.</summary>
    private async Task<string> PlanAndWait(string plan, string text = "note")
    {
        var id = await CreateNote(text);
        await Plan(new { subjectId = id, plan });
        Factory.Time.Advance(TimeSpan.FromDays(1));
        return id;
    }

    private async Task<ScheduledRun> OnlyRun() => (await Runs()).ShouldHaveSingleItem();

    private void ChangeDb(Action<AppDbContext> change)
    {
        using var scope = Factory.Services.CreateScope();
        change(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
