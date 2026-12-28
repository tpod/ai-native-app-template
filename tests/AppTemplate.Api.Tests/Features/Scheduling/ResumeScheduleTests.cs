using System.Net;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Scheduling;

public sealed class ResumeScheduleTests : PauseActionTestBase
{
    [Fact]
    [Covers("resume_schedule", Case.HappyPath)]
    public async Task Execute_PausedRecord_PlansAgain()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Paused(id);

        var (_, e) = await PreviewAndExecuteLater("resume_schedule", Note(id));

        e.ShouldSucceed();
        (await OnlyRun()).State.ShouldBe(RunState.Planned);
        (await History("schedule.resumed")).ShouldHaveSingleItem().AggregateId.ShouldBe(id);
        (await WithDb(db => db.SchedulePauses.CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task Preview_NotPaused_ChangesNothing()
    {
        var p = await Preview("resume_schedule", Note(await CreateNote()));

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("resume_schedule", Case.Stale)]
    public async Task Execute_AnotherRunPlannedSincePreview_ReturnsStale()
    {
        var id = await CreateNote();
        await Paused(id);
        var p = await Preview("resume_schedule", Note(id));
        await Plan(new { subjectId = id });

        (await Execute("resume_schedule", Note(id), TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("resume_schedule", "validation.failed")]
    public Task Preview_InvalidInput_ReturnsValidationFailed() => ShouldRefuseInvalidInput("resume_schedule");

    [Fact]
    [Covers("resume_schedule", "history.unknown_aggregate_type")]
    public Task Preview_UnknownType_ReturnsUnknownType() => ShouldNotKnowTheType("resume_schedule");

    [Fact]
    [Covers("resume_schedule", "schedule.subject_not_found")]
    public Task Preview_UnknownRecord_ReturnsNotFound() => ShouldNotFindTheRecord("resume_schedule");

    [Fact]
    [Covers("resume_schedule", "auth.forbidden")]
    public Task Preview_TypeTheCallerMayNotRead_IsForbidden() => ShouldNeedReadPermissionOfTheType("resume_schedule");

    [Fact]
    [Covers("resume_schedule", "auth.record_forbidden")]
    public Task Preview_RecordTheCallerMayNotManage_IsForbidden() => ShouldNeedAccess("resume_schedule");
}
