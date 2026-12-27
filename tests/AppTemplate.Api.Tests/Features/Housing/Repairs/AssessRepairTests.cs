using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class AssessRepairTests : RepairTestBase
{
    [Fact]
    [Covers("assess_repair", Case.HappyPath)]
    public async Task PreviewAndExecute_Routine_GivesTheRoutineDeadlineFromTheReport()
    {
        var repairId = await Report();
        Factory.Time.Advance(TimeSpan.FromDays(2));

        var (p, e) = await PreviewAndExecute("assess_repair", new { repairId, urgency = "routine" });

        p.Body.GetProperty("summary").GetString().ShouldBe("Assess the repair as routine.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("assessed");
        DeadlineOf(ResultOf(e)).ShouldBe("repair 2026-02-03T00:00");
    }

    [Fact]
    public async Task Execute_Emergency_CountsFromNow()
    {
        var repairId = await Report();
        Factory.Time.Advance(TimeSpan.FromHours(3));

        DeadlineOf(await Assess(repairId, "emergency")).ShouldBe("make_safe 2026-01-06T03:00");
    }

    [Fact]
    public async Task Execute_EmergencyThatWasReportedAsOne_KeepsTheEarlierDeadline()
    {
        var repairId = await Report(immediateDanger: true);
        Factory.Time.Advance(TimeSpan.FromHours(3));

        DeadlineOf(await Assess(repairId, "emergency")).ShouldBe("make_safe 2026-01-06T00:00");
    }

    [Fact]
    public async Task Execute_PossibleHazard_KeepsTheDeadlineOfTheReport()
    {
        var repairId = await Report();
        Factory.Time.Advance(TimeSpan.FromDays(2));

        DeadlineOf(await Assess(repairId, "possible_hazard")).ShouldBe("investigate 2026-01-20T00:00");
    }

    [Fact]
    public async Task Execute_PossibleHazardAfterEmergency_IsInvestigatedInDays()
    {
        var repairId = await Report();
        await Assess(repairId, "emergency");

        DeadlineOf(await Assess(repairId, "possible_hazard")).ShouldBe("investigate 2026-01-20T00:00");
    }

    [Fact]
    [Covers("assess_repair", "repair.health_risk_lowered")]
    [Covers("assess_repair", "rule.acknowledgement_required")]
    public async Task Execute_HealthRiskAsRoutine_NeedsAReason()
    {
        var repairId = await Report(healthRisk: true);
        var input = new { repairId, urgency = "routine" };
        var p = await Preview("assess_repair", input);

        var refused = await Execute("assess_repair", input, TokenOf(p));
        var accepted = await Execute(
            "assess_repair", new { repairId, urgency = "routine", acknowledgedRules = new[] { "repair.health_risk_lowered" } }, TokenOf(p), "tenant withdrew it by phone");

        refused.ShouldFailWith("rule.acknowledgement_required", HttpStatusCode.Conflict);
        accepted.ShouldSucceed();
    }

    [Fact]
    [Covers("assess_repair", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyReportedIt_IsForbidden()
        => (await Preview("assess_repair", new { repairId = await ReportAsOfficerOfNoBuilding(), urgency = "routine" }))
            .ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);

    [Fact]
    [Covers("assess_repair", "repair.already_investigated")]
    public async Task Preview_AfterTheInvestigation_IsRefused()
    {
        var repairId = await Report();
        await Assess(repairId, "possible_hazard");
        await Investigate(repairId);

        (await Preview("assess_repair", new { repairId, urgency = "routine" })).ShouldFailWith("repair.already_investigated", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("assess_repair", "repair.wrong_status")]
    public async Task Preview_WorkDone_ReturnsWrongStatus()
        => (await Preview("assess_repair", new { repairId = await ReportAndFinish(), urgency = "routine" }))
            .ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);

    [Fact]
    [Covers("assess_repair", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("assess_repair", new { repairId = Guid.NewGuid(), urgency = "routine" })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("assess_repair", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("assess_repair", new { repairId = Guid.Empty, urgency = "routine" })).ShouldHaveFieldError("repairId", "repair_id.not_empty");

    [Fact]
    public async Task Preview_UnknownUrgency_ReturnsEnum()
        => (await Preview("assess_repair", new { repairId = Guid.NewGuid(), urgency = 9 })).ShouldHaveFieldError("urgency", "urgency.enum");

    [Fact]
    [Covers("assess_repair", Case.Stale)]
    public async Task Execute_AssessedSincePreview_ReturnsStale()
    {
        var repairId = await Report();
        var p = await Preview("assess_repair", new { repairId, urgency = "routine" });
        await Assess(repairId, "possible_hazard");

        (await Execute("assess_repair", new { repairId, urgency = "routine" }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
