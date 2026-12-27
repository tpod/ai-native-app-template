using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

public sealed class SetWorkOrderDeadlineTests : WorkOrderTestBase
{
    [Fact]
    [Covers("set_work_order_deadline", Case.HappyPath)]
    public async Task PreviewAndExecute_RepairHasAnotherDeadline_TakesItOver()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        var repair = await Assess(repairId, "possible_hazard");

        var (_, e) = await PreviewAndExecute("set_work_order_deadline", new { workOrderId });

        e.ShouldSucceed();
        ResultOf(e).GetProperty("dueAt").GetDateTimeOffset().ShouldBe(repair.GetProperty("dueAt").GetDateTimeOffset());
        ResultOf(e).GetProperty("dueOn").GetString().ShouldBe(repair.GetProperty("dueOn").GetString());
    }

    [Fact]
    public async Task Preview_SameDeadline_ChangesNothing()
    {
        var (_, workOrderId) = await ReportAndOrder();

        var p = await Preview("set_work_order_deadline", new { workOrderId });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("set_work_order_deadline", "work_order.not_found")]
    public async Task Preview_UnknownWorkOrder_ReturnsNotFound()
        => (await Preview("set_work_order_deadline", new { workOrderId = Guid.NewGuid() })).ShouldFailWith("work_order.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("set_work_order_deadline", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoSeesItOnlyThroughTheFirm_IsForbidden()
    {
        var (_, workOrderId) = await ReportAndOrder();
        Factory.SetRoles(Rob, Role.Contractor, Role.Officer);
        SignInAs(Rob);

        (await Preview("set_work_order_deadline", new { workOrderId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("set_work_order_deadline", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("set_work_order_deadline", new { workOrderId = Guid.Empty })).ShouldHaveFieldError("workOrderId", "work_order_id.not_empty");

    [Fact]
    [Covers("set_work_order_deadline", Case.Stale)]
    public async Task Execute_VisitPlannedSincePreview_ReturnsStale()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        await Assess(repairId, "possible_hazard");
        var p = await Preview("set_work_order_deadline", new { workOrderId });
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });

        (await Execute("set_work_order_deadline", new { workOrderId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
