using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>A stopped group starts nothing, and a release keeps its limit.</summary>
public sealed class GroupStopTests : ScheduleTestBase
{
    private readonly BeforeNextSave _otherWriter = new();

    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Interceptors.Add(_otherWriter);
        return factory;
    }

    [Fact]
    public async Task Stop_NothingStarts_AndDatesStay()
    {
        await PlanDue(2);
        var dates = (await Runs()).ConvertAll(r => (r.DueAt, r.ReadyAt));
        await Stop();
        Factory.Time.Advance(TimeSpan.FromDays(3));

        (await RunScheduledAsync()).ShouldBe(0);

        var runs = await Runs();
        runs.ShouldAllBe(r => r.State == RunState.Planned && r.Attempts == 0);
        runs.ConvertAll(r => (r.DueAt, r.ReadyAt)).ShouldBe(dates);
        await Release();
        (await RunScheduledAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Stop_OtherGroupsGoOn()
    {
        await PlanDue(1);
        await PlanDue(1, "daily");
        await Stop();

        (await RunScheduledAsync()).ShouldBe(1);

        (await Runs()).Single(r => r.State == RunState.Done).Group.ShouldBe("daily");
    }

    [Fact]
    public async Task Release_ManyOverdue_KeepsTheLimit()
    {
        (await PreviewAndExecute("change_setting", new { name = "planned_note.per_hour", value = "5" })).execute.ShouldSucceed();
        await Stop();
        await PlanDue(12);
        Factory.Time.Advance(TimeSpan.FromDays(30));

        await Release();

        List<int> started = [];
        for (var hour = 0; hour < 3; hour++)
        {
            started.Add(await RunScheduledAsync());
            Factory.Time.Advance(TimeSpan.FromHours(1));
        }

        started.ShouldBe([5, 5, 2]);
    }

    [Fact]
    public async Task Stop_RunAlreadyExecuting_Finishes_AndTheRestOfTheBatchWaits()
    {
        await PlanDue(3);

        StopAtTheNextSave();

        await RunScheduledAsync();

        _otherWriter.HasRun.ShouldBeTrue();
        var runs = await Runs();
        runs.Select(r => r.State).ShouldBe([RunState.Done, RunState.Planned, RunState.Planned]);
        runs.Skip(1).ShouldAllBe(r => r.LeaseUntil == null && r.FirstStartedAt == null && r.Failures == 0);
        await Release();
        (await RunScheduledAsync()).ShouldBe(2);
        (await Runs()).ShouldAllBe(r => r.State == RunState.Done && r.Failures == 0);
    }

    [Fact]
    public async Task Stop_RetryLaterInTheBatch_KeepsItsFirstStart()
    {
        await PlanAndWait("act_throw");
        await RunScheduledAsync();
        var failed = await OnlyRun();
        failed.FirstStartedAt.ShouldNotBeNull();
        Factory.Time.Advance(TimeSpan.FromSeconds(10));
        await PlanDue(1);
        var later = Now.AddHours(1);
        ChangeDb(db => db.ScheduledRuns.Where(r => r.Id == failed.Id).ExecuteUpdate(s => s.SetProperty(r => r.DueAt, later)));
        StopAtTheNextSave();

        await RunScheduledAsync();

        _otherWriter.HasRun.ShouldBeTrue();
        var retry = (await Runs()).Single(r => r.Id == failed.Id);
        (retry.State, retry.LeaseUntil, retry.Failures).ShouldBe((RunState.Planned, null, 1));
        retry.Attempts.ShouldBe(failed.Attempts + 1);
        retry.FirstStartedAt.ShouldBe(failed.FirstStartedAt);
    }

    [Fact]
    public async Task Stop_GroupNoLongerDeclared_Waits()
    {
        await Stop();
        await PlanDue(1);
        ChangeDb(db =>
        {
            db.Database.ExecuteSql($"UPDATE ScheduledRuns SET \"Group\" = 'gone'");
            db.Database.ExecuteSql($"UPDATE ScheduleGroupStates SET Name = 'gone'");
        });

        (await RunScheduledAsync()).ShouldBe(0);

        var run = await OnlyRun();
        (run.State, run.Attempts).ShouldBe((RunState.Planned, 0));
    }

    [Fact]
    public async Task ExecuteLater_ReleaseWithMoreOverdue_Succeeds()
    {
        await PlanDue(1);
        await Stop();
        var p = await Preview("release_schedule_group", new { group = "test" });
        await PlanDue(1);

        var e = await Execute("release_schedule_group", new { group = "test" }, TokenOf(p));

        e.ShouldSucceed();
        p.Body.GetProperty("summary").GetString().ShouldBe("Release 'Test'. 1 run is overdue and may start at once.");
    }

    /// <summary>The first run of the claimed batch is at its save when the stop comes.</summary>
    private void StopAtTheNextSave() => _otherWriter.Run(() => ChangeDb(db =>
    {
        var state = ScheduleGroupState.Running(ScheduleGroupStateId.From(Guid.CreateVersion7()), "test");
        state.Stop(Now);
        db.Add(state);
        db.SaveChanges();
    }));

    /// <summary>Plans a run on each of <paramref name="count"/> new notes, and moves the clock past their date.</summary>
    private async Task PlanDue(int count, string group = "test")
    {
        for (var i = 0; i < count; i++)
        {
            await Plan(new { subjectId = await CreateNote(), due = "at", at = Now.AddSeconds(1), group });
        }

        Factory.Time.Advance(TimeSpan.FromSeconds(1));
    }

    private async Task Stop() => (await PreviewAndExecuteLater("stop_schedule_group", new { group = "test" })).execute.ShouldSucceed();

    private async Task Release() => (await PreviewAndExecuteLater("release_schedule_group", new { group = "test" })).execute.ShouldSucceed();
}
