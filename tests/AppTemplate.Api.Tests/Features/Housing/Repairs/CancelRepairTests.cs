using System.Net;
using AppTemplate.Api.Tests.Features.Housing.WorkOrders;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class CancelRepairTests : WorkOrderTestBase
{
    [Fact]
    [Covers("cancel_repair", Case.HappyPath)]
    public async Task PreviewAndExecute_Reported_CancelsAndDropsTheDeadline()
    {
        var (_, e) = await PreviewAndExecute("cancel_repair", new { repairId = await Report() });

        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("cancelled");
        ResultOf(e).GetProperty("dueFor").GetString().ShouldBeNull();
    }

    [Fact]
    [Covers("cancel_repair", "repair.wrong_status")]
    public async Task Preview_WorkDone_ReturnsWrongStatus()
        => (await Preview("cancel_repair", new { repairId = await ReportAndFinish() })).ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);

    [Fact]
    [Covers("cancel_repair", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyReportedIt_IsForbidden()
        => (await Preview("cancel_repair", new { repairId = await ReportAsOfficerOfNoBuilding() })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);

    [Fact]
    [Covers("cancel_repair", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("cancel_repair", new { repairId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("cancel_repair", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("cancel_repair", new { repairId = Guid.Empty })).ShouldHaveFieldError("repairId", "repair_id.not_empty");

    [Fact]
    [Covers("cancel_repair", Case.Stale)]
    public async Task Execute_AssessedSincePreview_ReturnsStale()
    {
        var repairId = await Report();
        var p = await Preview("cancel_repair", new { repairId });
        await Assess(repairId, "routine");

        (await Execute("cancel_repair", new { repairId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("cancel_repair", "repair.has_open_work_orders")]
    public async Task Preview_WorkOrderIsOpen_ReturnsHasOpenWorkOrders()
    {
        var (repairId, _) = await ReportAndOrder();

        (await Preview("cancel_repair", new { repairId })).ShouldFailWith("repair.has_open_work_orders", HttpStatusCode.Conflict);
    }
}
