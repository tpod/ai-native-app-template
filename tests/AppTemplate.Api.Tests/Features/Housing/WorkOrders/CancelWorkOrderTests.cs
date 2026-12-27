using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

public sealed class CancelWorkOrderTests : WorkOrderTestBase
{
    [Fact]
    [Covers("cancel_work_order", Case.HappyPath)]
    public async Task PreviewAndExecute_Open_LetsTheRepairGo()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        (await Preview("cancel_repair", new { repairId })).ShouldFailWith("repair.has_open_work_orders", HttpStatusCode.Conflict);

        var (_, e) = await PreviewAndExecute("cancel_work_order", new { workOrderId });

        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("cancelled");
        (await GetRepair(repairId)).GetProperty("status").GetString().ShouldBe("assessed");
        (await Preview("cancel_repair", new { repairId })).ShouldSucceed();
    }

    [Fact]
    [Covers("cancel_work_order", "work_order.finished")]
    public async Task Preview_Done_ReturnsFinished()
    {
        var (_, workOrderId) = await ReportAndOrder();
        await Do("complete_work_order", new { workOrderId });

        (await Preview("cancel_work_order", new { workOrderId })).ShouldFailWith("work_order.finished", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("cancel_work_order", "work_order.not_found")]
    public async Task Preview_UnknownWorkOrder_ReturnsNotFound()
        => (await Preview("cancel_work_order", new { workOrderId = Guid.NewGuid() })).ShouldFailWith("work_order.not_found", HttpStatusCode.NotFound);

    /// <summary>Someone with both roles sees the job through the firm, and is no officer of the building.</summary>
    [Fact]
    [Covers("cancel_work_order", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoSeesItOnlyThroughTheFirm_IsForbidden()
    {
        var (_, workOrderId) = await ReportAndOrder();
        Factory.SetRoles(Rob, Role.Contractor, Role.Officer);
        SignInAs(Rob);

        (await Query("get_work_order", new { workOrderId })).ShouldSucceed();
        (await Preview("cancel_work_order", new { workOrderId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("cancel_work_order", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("cancel_work_order", new { workOrderId = Guid.Empty })).ShouldHaveFieldError("workOrderId", "work_order_id.not_empty");

    [Fact]
    [Covers("cancel_work_order", Case.Stale)]
    public async Task Execute_DoneSincePreview_ReturnsStale()
    {
        var (_, workOrderId) = await ReportAndOrder();
        var p = await Preview("cancel_work_order", new { workOrderId });
        await Do("complete_work_order", new { workOrderId });

        (await Execute("cancel_work_order", new { workOrderId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
