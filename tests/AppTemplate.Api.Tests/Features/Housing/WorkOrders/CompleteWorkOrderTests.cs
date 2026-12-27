using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

public sealed class CompleteWorkOrderTests : WorkOrderTestBase
{
    [Fact]
    [Covers("complete_work_order", Case.HappyPath)]
    public async Task PreviewAndExecute_ByTheContractorWithoutAPlannedVisit_IsDone()
    {
        var (_, workOrderId) = await ReportAndOrder();
        SignInAs(Rob);

        var (_, e) = await PreviewAndExecute("complete_work_order", new { workOrderId });

        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("done");
    }

    [Fact]
    public async Task Preview_DoneAlready_ChangesNothing()
    {
        var (_, workOrderId) = await ReportAndOrder();
        await Do("complete_work_order", new { workOrderId });

        var p = await Preview("complete_work_order", new { workOrderId });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("complete_work_order", "work_order.finished")]
    public async Task Preview_Cancelled_ReturnsFinished()
    {
        var (_, workOrderId) = await ReportAndOrder();
        await Do("cancel_work_order", new { workOrderId });

        (await Preview("complete_work_order", new { workOrderId })).ShouldFailWith("work_order.finished", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("complete_work_order", "work_order.not_found")]
    public async Task Preview_UnknownWorkOrder_ReturnsNotFound()
        => (await Preview("complete_work_order", new { workOrderId = Guid.NewGuid() })).ShouldFailWith("work_order.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("complete_work_order", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("complete_work_order", new { workOrderId = Guid.Empty })).ShouldHaveFieldError("workOrderId", "work_order_id.not_empty");

    [Fact]
    [Covers("complete_work_order", Case.Stale)]
    public async Task Execute_VisitPlannedSincePreview_ReturnsStale()
    {
        var (_, workOrderId) = await ReportAndOrder();
        var p = await Preview("complete_work_order", new { workOrderId });
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });

        (await Execute("complete_work_order", new { workOrderId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
