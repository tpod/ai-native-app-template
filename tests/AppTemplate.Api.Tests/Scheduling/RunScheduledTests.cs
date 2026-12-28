using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>A due run takes effect once, in the save that marks it done.</summary>
public sealed class RunScheduledTests : ScheduleTestBase
{
    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

    private readonly BeforeNextSave _otherWriter = new();
    private readonly HoldAfterSave _slowSave = new();

    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Interceptors.Add(_otherWriter);
        factory.Interceptors.Add(_slowSave);
        factory.Settings["Scheduler:RunTimeout"] = "00:00:02";
        return factory;
    }

    [Fact]
    public async Task Run_BeforeDue_DoesNothing()
    {
        await Plan(new { subjectId = await CreateNote() });
        Factory.Time.Advance(OneDay - TimeSpan.FromSeconds(1));

        (await RunScheduledAsync()).ShouldBe(0);

        (await Runs()).ShouldHaveSingleItem().State.ShouldBe(RunState.Planned);
    }

    [Fact]
    public async Task Run_Due_ExecutesOnceAndMarksDone()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        Factory.Time.Advance(OneDay);

        (await RunScheduledAsync()).ShouldBe(1);
        (await RunScheduledAsync()).ShouldBe(0);

        var run = (await Runs()).ShouldHaveSingleItem();
        run.State.ShouldBe(RunState.Done);
        (run.OpenKey, run.LeaseUntil, run.Failures).ShouldBe((null, null, 0));
        run.CompletedAt.ShouldBe(Now);
        run.FirstStartedAt.ShouldBe(Now);
        var row = (await History("note.edited")).ShouldHaveSingleItem();
        row.AggregateId.ShouldBe(id);
        row.ExecutionId.ShouldBe(run.ExecutionId.ShouldNotBeNull());
        row.Reason.ShouldBe("Nobody stamped the note");
        (row.CauseKind, row.CauseName, row.CauseReference).ShouldBe((Cause.KindSchedule, "stamp", run.Id.ToString()));
        row.CauseDueAt.ShouldBe(run.DueAt);
        row.CausationId.ShouldBe(run.PlannedByHistoryId);
        (row.Channel, row.UserId).ShouldBe((ActionCaller.InProcessChannel, null));
    }

    [Fact]
    public async Task Run_ActionChangesNothing_IsStillDone()
    {
        await Plan(new { subjectId = await CreateNote(), plan = "act_nothing" });
        var before = (await History()).Count;
        Factory.Time.Advance(OneDay);

        (await RunScheduledAsync()).ShouldBe(1);
        (await RunScheduledAsync()).ShouldBe(0);

        (await Runs()).ShouldHaveSingleItem().State.ShouldBe(RunState.Done);
        (await History()).Count.ShouldBe(before);
    }

    [Fact]
    public async Task Run_CancelledDuringTheRun_HasNoEffect()
    {
        await Plan(new { subjectId = await CreateNote() });
        Factory.Time.Advance(OneDay);
        _otherWriter.Run(() => ChangeRun(r => r.Cancel(Now)));

        await RunScheduledAsync();

        _otherWriter.HasRun.ShouldBeTrue();
        (await Runs()).ShouldHaveSingleItem().State.ShouldBe(RunState.Cancelled);
        (await History("note.edited")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_MovedDuringTheRun_KeepsTheNewPlan()
    {
        await Plan(new { subjectId = await CreateNote() });
        Factory.Time.Advance(OneDay);
        var later = Now.AddDays(3);
        _otherWriter.Run(() => ChangeRun(r => r.Move(later, "moved")));

        await RunScheduledAsync();

        _otherWriter.HasRun.ShouldBeTrue();
        var run = (await Runs()).ShouldHaveSingleItem();
        (run.State, run.DueAt, run.ReadyAt, run.Failures).ShouldBe((RunState.Planned, later, later, 0));
        (await History("note.edited")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_CancelsItsSiblings_KeepsItself()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, plan = "act_cancel_siblings" });
        await Plan(new { subjectId = id, purpose = "second", afterHours = 48 });
        await Plan(new { subjectId = id, purpose = "third", afterHours = 72 });
        Factory.Time.Advance(OneDay);

        await RunScheduledAsync();

        (await Runs()).Select(r => (r.Purpose, r.State)).ShouldBe(
            [("stamp", RunState.Done), ("second", RunState.Cancelled), ("third", RunState.Cancelled)]);
    }

    [Fact]
    public async Task Run_ChangesAnotherRecord_KeepsWhyOnTheSubject()
    {
        var other = await CreateNote("other");
        await Plan(new { subjectId = await CreateNote(), noteId = other });
        Factory.Time.Advance(OneDay);

        await RunScheduledAsync();

        var row = (await History("note.edited")).ShouldHaveSingleItem();
        row.AggregateId.ShouldBe(other);
        row.Reason.ShouldBeNull();
        row.CauseKind.ShouldBe(Cause.KindSchedule);
    }

    [Fact]
    public async Task Run_PlansItsOwnPurposeAgain_LeavesOneOpenRun()
    {
        await Plan(new { subjectId = await CreateNote(), plan = "act_plan_again" });
        Factory.Time.Advance(OneDay);

        await RunScheduledAsync();

        var runs = await Runs();
        runs.Select(r => r.State).ShouldBe([RunState.Done, RunState.Planned]);
        runs[1].DueAt.ShouldBe(Now.AddDays(1));
        runs[1].PlannedBy.ShouldNotBeNull().CauseReference.ShouldBe(runs[0].Id.ToString());
    }

    [Fact]
    public async Task Run_CrashedBeforeSave_RunsAfterTheLease()
    {
        await Plan(new { subjectId = await CreateNote() });
        Factory.Time.Advance(OneDay);
        await using (var scope = Factory.Services.CreateAsyncScope())
        {
            var claimed = await scope.ServiceProvider.GetRequiredService<ScheduledRunStore>().ClaimAsync("test", 10, 10, Now, Now.AddSeconds(60), Ct);
            claimed.Count.ShouldBe(1);
        }

        Factory.Time.Advance(TimeSpan.FromSeconds(59));
        (await RunScheduledAsync()).ShouldBe(0);
        Factory.Time.Advance(TimeSpan.FromSeconds(2));
        (await RunScheduledAsync()).ShouldBe(1);

        var run = (await Runs()).ShouldHaveSingleItem();
        (run.State, run.Failures).ShouldBe((RunState.Done, 1));
        (await History("note.edited")).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Load_RunMovedSinceItsClaim_LeavesItOut()
    {
        await Plan(new { subjectId = await CreateNote() });
        Factory.Time.Advance(OneDay);
        await using var scope = Factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScheduledRunStore>();
        var claimed = await store.ClaimAsync("test", 10, 10, Now, Now.AddSeconds(60), Ct);
        (await store.LoadAsync(claimed, Ct)).Count.ShouldBe(1);

        (await PreviewAndExecute("move_scheduled_run", new { runId = claimed.ShouldHaveSingleItem(), dueAt = Now.AddDays(1) })).execute.ShouldSucceed();

        (await store.LoadAsync(claimed, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Run_TimedOutButSaved_HasOneEffect()
    {
        await Plan(new { subjectId = await CreateNote() });
        Factory.Time.Advance(OneDay);
        _slowSave.Hold();

        (await RunScheduledAsync()).ShouldBe(1);
        _slowSave.Release();
        Factory.Time.Advance(TimeSpan.FromHours(2));
        (await RunScheduledAsync()).ShouldBe(0);

        _slowSave.HasHeld.ShouldBeTrue();
        (await Runs()).ShouldHaveSingleItem().State.ShouldBe(RunState.Done);
        (await History("note.edited")).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Run_TwoDueForOneRecord_RunsOneAfterTheOther()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, purpose = "later", text = "second", afterHours = 24 });
        await Plan(new { subjectId = id, purpose = "sooner", text = "first", afterHours = 23 });
        Factory.Time.Advance(OneDay);

        (await RunScheduledAsync()).ShouldBe(2);

        (await Runs()).ShouldAllBe(r => r.State == RunState.Done);
        (await History("note.edited")).Select(h => h.CauseName).ShouldBe(["sooner", "later"]);
    }

    [Fact]
    public async Task Retention_FinishedRunsOlderThan90Days_AreDeleted()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Plan(new { subjectId = id, purpose = "stuck", afterHours = 48 });
        Factory.Time.Advance(OneDay);
        await RunScheduledAsync();
        ChangeRun(r => r.Flag("note.locked", "stuck"), "stuck");
        Factory.Time.Advance(TimeSpan.FromDays(91));

        await using var scope = Factory.Services.CreateAsyncScope();
        var deleted = await scope.ServiceProvider.GetRequiredService<ScheduledRunStore>().DeleteFinishedBeforeAsync(Now.AddDays(-90), Ct);

        deleted.ShouldBe(1);
        (await Runs()).ShouldHaveSingleItem().Purpose.ShouldBe("stuck");
    }

    /// <summary>Another writer changes a run, without history.</summary>
    private void ChangeRun(Action<ScheduledRun> change, string purpose = "stamp")
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        change(db.ScheduledRuns.Single(r => r.Purpose == purpose));
        db.SaveChanges();
    }

    /// <summary>Lets a save commit and then keeps its caller waiting, as a slow connection does.</summary>
    private sealed class HoldAfterSave : SaveChangesInterceptor
    {
        private TaskCompletionSource? _gate;

        public bool HasHeld { get; private set; }

        public void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _gate?.SetResult();

        public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            if (_gate is { Task.IsCompleted: false } gate)
            {
                HasHeld = true;
                await gate.Task;
            }

            return result;
        }
    }
}
