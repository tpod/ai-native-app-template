using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class RecordInvestigationTests : RepairTestBase
{
    private async Task<Guid> PossibleHazard(bool inspectionRequested = false)
    {
        var repairId = await Report(inspectionRequested: inspectionRequested);
        await Assess(repairId, "possible_hazard");
        return repairId;
    }

    [Fact]
    [Covers("record_investigation", Case.HappyPath)]
    public async Task PreviewAndExecute_SignificantHazard_IsMadeSafeInWorkingDays()
    {
        var repairId = await PossibleHazard();
        Factory.Time.Advance(TimeSpan.FromDays(2));

        var (p, e) = await PreviewAndExecute("record_investigation", InvestigationOf(repairId, concludedOn: "2026-01-06"));

        p.Body.GetProperty("summary").GetString().ShouldBe("Record an investigation that found a significant hazard.");
        e.ShouldSucceed();

        // Both count from the day it was concluded, not from the day it was recorded.
        DeadlineOf(ResultOf(e)).ShouldBe("make_safe 2026-01-14T00:00");
        ResultOf(e).GetProperty("findingsDueAt").GetDateTimeOffset().ShouldBe(new DateTimeOffset(2026, 1, 10, 0, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("no_hazard", "repair 2026-02-03T00:00")]
    [InlineData("emergency_hazard", "make_safe 2026-01-06T00:00")]
    public async Task Execute_OtherOutcomes_SetTheirOwnDeadline(string outcome, string deadline)
        => DeadlineOf(await Investigate(await PossibleHazard(), outcome)).ShouldBe(deadline);

    [Fact]
    [Covers("record_investigation", "repair.requested_inspection")]
    [Covers("record_investigation", "rule.blocked")]
    public async Task Preview_NoInspectionThoughAskedFor_IsBlocked()
    {
        var blocked = await Preview("record_investigation", InvestigationOf(await PossibleHazard(inspectionRequested: true), physicalInspection: false));

        blocked.ShouldFailWith("rule.blocked", HttpStatusCode.Conflict);
        blocked.Body.GetProperty("details").GetProperty("rules")[0].GetProperty("id").GetString().ShouldBe("repair.requested_inspection");
    }

    [Fact]
    [Covers("record_investigation", "repair.investigation_date")]
    public async Task Preview_BeforeTheReportOrTomorrow_ReturnsInvestigationDate()
    {
        var repairId = await PossibleHazard();

        foreach (var concludedOn in new[] { "2026-01-04", "2026-01-06" })
        {
            (await Preview("record_investigation", InvestigationOf(repairId, concludedOn: concludedOn)))
                .ShouldFailWith("repair.investigation_date", HttpStatusCode.Conflict);
        }
    }

    [Fact]
    [Covers("record_investigation", "repair.wrong_status")]
    public async Task Preview_NotAssessedYet_ReturnsWrongStatus()
        => (await Preview("record_investigation", InvestigationOf(await Report()))).ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);

    [Fact]
    public async Task Execute_AfterTheWork_SetsNoDeadlineForTheWork()
    {
        var repair = await Investigate(await ReportAndFinish("possible_hazard"));

        repair.GetProperty("status").GetString().ShouldBe("work_done");
        repair.GetProperty("dueAt").GetString().ShouldBeNull();
        repair.GetProperty("findingsDueAt").GetString().ShouldNotBeNull();
    }

    [Fact]
    [Covers("record_investigation", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyReportedIt_IsForbidden()
        => (await Preview("record_investigation", InvestigationOf(await ReportAsOfficerOfNoBuilding())))
            .ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);

    [Fact]
    [Covers("record_investigation", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("record_investigation", InvestigationOf(Guid.NewGuid()))).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("record_investigation", "validation.failed")]
    public async Task Preview_NoFindings_ReturnsEmpty()
        => (await Preview(
                "record_investigation",
                new { repairId = Guid.NewGuid(), outcome = "no_hazard", physicalInspection = true, findings = "", concludedOn = "2026-01-05" }))
            .ShouldHaveFieldError("findings", "investigation_findings.empty");

    [Fact]
    public async Task Preview_UnknownOutcome_ReturnsEnum()
        => (await Preview(
                "record_investigation",
                new { repairId = Guid.NewGuid(), outcome = 9, physicalInspection = true, findings = "Mould.", concludedOn = "2026-01-05" }))
            .ShouldHaveFieldError("outcome", "outcome.enum");

    [Fact]
    [Covers("record_investigation", Case.Stale)]
    public async Task Execute_InvestigatedSincePreview_ReturnsStale()
    {
        var repairId = await PossibleHazard();
        var p = await Preview("record_investigation", InvestigationOf(repairId));
        await Investigate(repairId, "no_hazard");

        (await Execute("record_investigation", InvestigationOf(repairId), TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
