using System.Net;
using AppTemplate.Api.Tests.Features.Housing.WorkOrders;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class CloseRepairTests : WorkOrderTestBase
{
    [Fact]
    [Covers("close_repair", Case.HappyPath)]
    public async Task PreviewAndExecute_Confirmed_Closes()
    {
        var repairId = await ReportAndFinish();
        await Do("confirm_repair", new { repairId });

        var (p, e) = await PreviewAndExecute("close_repair", new { repairId });

        p.Body.GetProperty("warnings").GetArrayLength().ShouldBe(0);
        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("closed");
    }

    [Fact]
    public async Task Preview_NotConfirmed_Warns()
        => (await Preview("close_repair", new { repairId = await ReportAndFinish() }))
            .Body.GetProperty("warnings").EnumerateArray().ShouldHaveSingleItem().GetProperty("code").GetString().ShouldBe("repair.not_confirmed");

    [Fact]
    [Covers("close_repair", "repair.hazard_needs_investigation")]
    [Covers("close_repair", "rule.blocked")]
    public async Task Preview_HazardWithoutInvestigation_IsBlockedUntilThereIsOne()
    {
        var repairId = await ReportAndFinish("possible_hazard");

        var blocked = await Preview("close_repair", new { repairId });

        blocked.ShouldFailWith("rule.blocked", HttpStatusCode.Conflict);
        blocked.Body.GetProperty("details").GetProperty("rules")[0].GetProperty("id").GetString().ShouldBe("repair.hazard_needs_investigation");
        var checkedNow = await Query("check_rules", new { aggregateType = "Repair", aggregateId = repairId });
        checkedNow.Body.GetRawText().ShouldContain("\"broken\"");
        await Investigate(repairId, "no_hazard");
        (await Preview("close_repair", new { repairId })).ShouldSucceed();
    }

    [Fact]
    [Covers("close_repair", "repair.wrong_status")]
    public async Task Preview_WorkNotDone_ReturnsWrongStatus()
        => (await Preview("close_repair", new { repairId = await Report() })).ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);

    [Fact]
    [Covers("close_repair", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyReportedIt_IsForbidden()
        => (await Preview("close_repair", new { repairId = await ReportAsOfficerOfNoBuilding() })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);

    [Fact]
    [Covers("close_repair", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("close_repair", new { repairId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("close_repair", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("close_repair", new { repairId = Guid.Empty })).ShouldHaveFieldError("repairId", "repair_id.not_empty");

    [Fact]
    [Covers("close_repair", Case.Stale)]
    public async Task Execute_OpenedAgainSincePreview_ReturnsStale()
    {
        var repairId = await ReportAndFinish();
        var p = await Preview("close_repair", new { repairId });
        await Do("reopen_repair", new { repairId });

        (await Execute("close_repair", new { repairId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    /// <summary>A job for what is left after the work was done, such as painting.</summary>
    [Fact]
    [Covers("close_repair", "repair.open_work_orders")]
    public async Task Close_WithAJobForWhatIsLeft_IsBlockedUntilItEnds()
    {
        var repairId = await ReportAndFinish();
        var workOrderId = await CreateOrder(repairId);

        BlockingRulesOf(await Preview("close_repair", new { repairId })).ShouldBe(["repair.open_work_orders"]);

        await Do("complete_work_order", new { workOrderId });
        await DrainOutboxAsync();
        (await Preview("close_repair", new { repairId })).ShouldSucceed();
    }
}
