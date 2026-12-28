using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class RetryScheduledRunTests : RunActionTestBase
{
    [Fact]
    [Covers("retry_scheduled_run", Case.HappyPath)]
    public async Task Execute_ObstacleGone_RunsAgain()
    {
        var run = await RunThatNeedsAttention();
        var input = System.Text.Json.JsonSerializer.Serialize(new { noteId = run.SubjectId, text = "stamped" });
        ChangeDb(db => db.Database.ExecuteSql($"UPDATE ScheduledRuns SET Input = {input}"));

        var (p, e) = await PreviewAndExecuteLater("retry_scheduled_run", new { runId = run.Id });

        e.ShouldSucceed();
        ChangeOf(p, "state").GetProperty("after").GetString().ShouldBe("Planned");
        var planned = await OnlyRun();
        (planned.State, planned.DueAt, planned.ReadyAt, planned.Failures, planned.LastErrorCode).ShouldBe((RunState.Planned, run.DueAt, Now, 0, null));
        (await History("schedule.run_retried")).ShouldHaveSingleItem().AggregateId.ShouldBe(run.SubjectId);
        (await RunScheduledAsync()).ShouldBe(1);
        (await OnlyRun()).State.ShouldBe(RunState.Done);
    }

    [Fact]
    [Covers("retry_scheduled_run", Case.Stale)]
    public async Task Execute_RecordChangedSincePreview_ReturnsStale() => await ShouldGoStale("retry_scheduled_run", await RunThatNeedsAttention());

    [Fact]
    [Covers("retry_scheduled_run", "validation.failed")]
    public Task Preview_EmptyId_ReturnsValidationFailed() => ShouldRefuseAnEmptyId("retry_scheduled_run");

    [Fact]
    [Covers("retry_scheduled_run", "schedule.run_not_found")]
    public Task Preview_UnknownRun_ReturnsNotFound() => ShouldNotFindAnUnknownRun("retry_scheduled_run");

    [Fact]
    [Covers("retry_scheduled_run", "schedule.run_state")]
    public async Task Preview_PlannedRun_ReturnsRunState()
        => (await Preview("retry_scheduled_run", new { runId = (await PlannedRun()).Id })).ShouldFailWith("schedule.run_state", HttpStatusCode.Conflict);

    [Fact]
    [Covers("retry_scheduled_run", "auth.forbidden")]
    public async Task Preview_TypeTheCallerMayNotRead_IsForbidden() => await ShouldNeedReadPermission("retry_scheduled_run", await RunThatNeedsAttention());

    [Fact]
    [Covers("retry_scheduled_run", "auth.record_forbidden")]
    public Task Preview_RecordTheCallerMayNotManage_IsForbidden() => ShouldNeedAccessToTheRecord("retry_scheduled_run");
}
