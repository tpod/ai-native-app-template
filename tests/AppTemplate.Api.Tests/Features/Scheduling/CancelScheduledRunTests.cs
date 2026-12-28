using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class CancelScheduledRunTests : RunActionTestBase
{
    [Fact]
    [Covers("cancel_scheduled_run", Case.HappyPath)]
    public async Task Execute_PlannedRun_NeverRuns()
    {
        var run = await PlannedRun();

        var (p, e) = await PreviewAndExecuteLater("cancel_scheduled_run", new { runId = run.Id });

        e.ShouldSucceed();
        ChangeOf(p, "state").GetProperty("after").GetString().ShouldBe("Cancelled");
        e.Body.GetProperty("result").GetProperty("state").GetString().ShouldBe("cancelled");
        (await History("schedule.run_cancelled")).ShouldHaveSingleItem().AggregateId.ShouldBe(run.SubjectId);
        Factory.Time.Advance(TimeSpan.FromDays(2));
        (await RunScheduledAsync()).ShouldBe(0);
        (await OnlyRun()).State.ShouldBe(RunState.Cancelled);
    }

    [Fact]
    public async Task Execute_RunThatNeedsAttention_IsCancelledAndMakesRoom()
    {
        var run = await RunThatNeedsAttention();

        (await PreviewAndExecute("cancel_scheduled_run", new { runId = run.Id })).execute.ShouldSucceed();

        await Plan(new { subjectId = run.SubjectId });
        (await Runs()).Select(r => r.State).ShouldBe([RunState.Cancelled, RunState.Planned]);
    }

    [Fact]
    [Covers("cancel_scheduled_run", Case.Stale)]
    public async Task Execute_RecordChangedSincePreview_ReturnsStale() => await ShouldGoStale("cancel_scheduled_run", await PlannedRun());

    [Fact]
    [Covers("cancel_scheduled_run", "validation.failed")]
    public Task Preview_EmptyId_ReturnsValidationFailed() => ShouldRefuseAnEmptyId("cancel_scheduled_run");

    [Fact]
    [Covers("cancel_scheduled_run", "schedule.run_not_found")]
    public Task Preview_UnknownRun_ReturnsNotFound() => ShouldNotFindAnUnknownRun("cancel_scheduled_run");

    [Fact]
    [Covers("cancel_scheduled_run", "schedule.run_state")]
    public async Task Preview_FinishedRun_ReturnsRunState()
        => (await Preview("cancel_scheduled_run", new { runId = (await FinishedRun()).Id })).ShouldFailWith("schedule.run_state", HttpStatusCode.Conflict);

    [Fact]
    [Covers("cancel_scheduled_run", "auth.forbidden")]
    public async Task Preview_TypeTheCallerMayNotRead_IsForbidden() => await ShouldNeedReadPermission("cancel_scheduled_run", await PlannedRun());

    [Fact]
    [Covers("cancel_scheduled_run", "auth.record_forbidden")]
    public Task Preview_RecordTheCallerMayNotManage_IsForbidden() => ShouldNeedAccessToTheRecord("cancel_scheduled_run");
}
