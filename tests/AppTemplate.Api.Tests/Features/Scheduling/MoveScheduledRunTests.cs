using System.Net;
using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class MoveScheduledRunTests : RunActionTestBase
{
    [Fact]
    [Covers("move_scheduled_run", Case.HappyPath)]
    public async Task Execute_NewDate_RunsThen()
    {
        var run = await PlannedRun();
        var date = Now.AddDays(5).ToOffset(TimeSpan.FromHours(2));

        var (p, e) = await PreviewAndExecuteLater("move_scheduled_run", new { runId = run.Id, dueAt = date });

        e.ShouldSucceed();
        ChangeOf(p, "dueAt").GetProperty("after").GetDateTimeOffset().ShouldBe(date);
        var moved = await OnlyRun();
        (moved.DueAt, moved.ReadyAt, moved.DueRule).ShouldBe((date, date, "Moved by hand"));
        var row = (await History("schedule.run_moved")).ShouldHaveSingleItem();
        (row.AggregateId, moved.PlannedByHistoryId).ShouldBe((run.SubjectId, row.Id));
        Factory.Time.SetUtcNow(date.AddSeconds(-1));
        (await RunScheduledAsync()).ShouldBe(0);
        Factory.Time.SetUtcNow(date);
        (await RunScheduledAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task ExecuteLater_WithoutDate_IsDueNow()
    {
        var run = await PlannedRun();

        var (p, e) = await PreviewAndExecuteLater("move_scheduled_run", new { runId = run.Id });

        e.ShouldSucceed();
        ChangeOf(p, "dueAt").GetProperty("after").ToString().ShouldNotContain("20");
        (await OnlyRun()).DueAt.ShouldBe(Now);
        (await RunScheduledAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Execute_RunWithALocalTime_GetsTheExactDate()
    {
        await Plan(new { subjectId = await CreateNote(), due = "local", at = "2026-07-01T09:00:00Z" });
        var run = await OnlyRun();
        run.LocalTime.ShouldNotBeNull();
        var date = Now.AddMinutes(17);

        (await PreviewAndExecuteLater("move_scheduled_run", new { runId = run.Id, dueAt = date })).execute.ShouldSucceed();

        var moved = await OnlyRun();
        (moved.DueAt, moved.LocalTime, moved.TimeZone).ShouldBe((date, null, null));
    }

    [Fact]
    public async Task Execute_RunThatNeedsAttention_IsPlannedAgain()
    {
        var run = await RunThatNeedsAttention();

        (await PreviewAndExecuteLater("move_scheduled_run", new { runId = run.Id, dueAt = Now.AddDays(1) })).execute.ShouldSucceed();

        var moved = await OnlyRun();
        (moved.State, moved.LastError, moved.Failures).ShouldBe((RunState.Planned, null, 0));
    }

    [Fact]
    [Covers("move_scheduled_run", "schedule.due_in_past")]
    public async Task Preview_DateBeforeNow_ReturnsDueInPast()
    {
        var run = await PlannedRun();

        (await Preview("move_scheduled_run", new { runId = run.Id, dueAt = Now.AddSeconds(-1) }))
            .ShouldFailWith("schedule.due_in_past", HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    [Covers("move_scheduled_run", Case.Stale)]
    public async Task Execute_RecordChangedSincePreview_ReturnsStale() => await ShouldGoStale("move_scheduled_run", await PlannedRun());

    [Fact]
    [Covers("move_scheduled_run", "validation.failed")]
    public Task Preview_EmptyId_ReturnsValidationFailed() => ShouldRefuseAnEmptyId("move_scheduled_run");

    [Fact]
    [Covers("move_scheduled_run", "schedule.run_not_found")]
    public Task Preview_UnknownRun_ReturnsNotFound() => ShouldNotFindAnUnknownRun("move_scheduled_run");

    [Fact]
    [Covers("move_scheduled_run", "schedule.run_state")]
    public async Task Preview_FinishedRun_ReturnsRunState()
        => (await Preview("move_scheduled_run", new { runId = (await FinishedRun()).Id })).ShouldFailWith("schedule.run_state", HttpStatusCode.Conflict);

    [Fact]
    [Covers("move_scheduled_run", "auth.forbidden")]
    public async Task Preview_TypeTheCallerMayNotRead_IsForbidden() => await ShouldNeedReadPermission("move_scheduled_run", await PlannedRun());

    [Fact]
    [Covers("move_scheduled_run", "auth.record_forbidden")]
    public Task Preview_RecordTheCallerMayNotManage_IsForbidden() => ShouldNeedAccessToTheRecord("move_scheduled_run");
}
