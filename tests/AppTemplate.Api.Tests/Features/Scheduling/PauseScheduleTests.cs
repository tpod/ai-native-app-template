using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class PauseScheduleTests : PauseActionTestBase
{
    [Fact]
    [Covers("pause_schedule", Case.HappyPath)]
    public async Task Execute_TwoPlannedRuns_PausesBoth()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Plan(new { subjectId = id, purpose = "second" });

        var (_, e) = await PreviewAndExecuteLater("pause_schedule", new { subjectType = "note", subjectId = id.ToUpperInvariant() });

        e.ShouldSucceed();
        var runs = await Runs();
        runs.Count.ShouldBe(2);
        runs.ShouldAllBe(r => r.State == RunState.Paused && r.PausedAt == Now);
        var row = (await History("schedule.paused")).ShouldHaveSingleItem();
        row.AggregateId.ShouldBe(id);
        row.Payload.ShouldContain("2");
        e.Body.GetProperty("result").GetProperty("pausedAt").GetDateTimeOffset().ShouldBe(Now);
    }

    [Fact]
    public async Task Preview_AlreadyPaused_ChangesNothing()
    {
        var id = await CreateNote();
        await Paused(id);

        var p = await Preview("pause_schedule", Note(id));

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("pause_schedule", Case.Stale)]
    public async Task Execute_AnotherRunPlannedSincePreview_ReturnsStale()
    {
        var id = await CreateNote();
        var p = await Preview("pause_schedule", Note(id));
        await Plan(new { subjectId = id });

        (await Execute("pause_schedule", Note(id), TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("pause_schedule", "validation.failed")]
    public Task Preview_InvalidInput_ReturnsValidationFailed() => ShouldRefuseInvalidInput("pause_schedule");

    [Fact]
    [Covers("pause_schedule", "history.unknown_aggregate_type")]
    public Task Preview_UnknownType_ReturnsUnknownType() => ShouldNotKnowTheType("pause_schedule");

    [Fact]
    [Covers("pause_schedule", "schedule.subject_not_found")]
    public Task Preview_UnknownRecord_ReturnsNotFound() => ShouldNotFindTheRecord("pause_schedule");

    [Fact]
    [Covers("pause_schedule", "auth.forbidden")]
    public Task Preview_TypeTheCallerMayNotRead_IsForbidden() => ShouldNeedReadPermissionOfTheType("pause_schedule");

    [Fact]
    [Covers("pause_schedule", "auth.record_forbidden")]
    public Task Preview_RecordTheCallerMayNotManage_IsForbidden() => ShouldNeedAccess("pause_schedule");
}
