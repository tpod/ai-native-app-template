using System.Net;
using AppTemplate.Api.Tests.Features.Housing.WorkOrders;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class RecordWorkDoneTests : WorkOrderTestBase
{
    [Fact]
    [Covers("record_work_done", Case.HappyPath)]
    public async Task PreviewAndExecute_Assessed_WaitsForNothingAnyMore()
    {
        var repairId = await Report();
        await Assess(repairId, "routine");

        var (_, e) = await PreviewAndExecute("record_work_done", new { repairId });

        e.ShouldSucceed();
        ResultOf(e).GetProperty("status").GetString().ShouldBe("work_done");
        ResultOf(e).GetProperty("dueAt").GetString().ShouldBeNull();
    }

    [Fact]
    public async Task Preview_DoneAlready_ChangesNothing()
    {
        var p = await Preview("record_work_done", new { repairId = await ReportAndFinish() });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("record_work_done", "repair.wrong_status")]
    public async Task Preview_NotAssessedYet_ReturnsWrongStatus()
        => (await Preview("record_work_done", new { repairId = await Report() })).ShouldFailWith("repair.wrong_status", HttpStatusCode.Conflict);

    [Fact]
    [Covers("record_work_done", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyReportedIt_IsForbidden()
        => (await Preview("record_work_done", new { repairId = await ReportAsOfficerOfNoBuilding() }))
            .ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);

    [Fact]
    [Covers("record_work_done", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("record_work_done", new { repairId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("record_work_done", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("record_work_done", new { repairId = Guid.Empty })).ShouldHaveFieldError("repairId", "repair_id.not_empty");

    [Fact]
    [Covers("record_work_done", Case.Stale)]
    public async Task Execute_AssessedAgainSincePreview_ReturnsStale()
    {
        var repairId = await Report();
        await Assess(repairId, "routine");
        var p = await Preview("record_work_done", new { repairId });
        await Assess(repairId, "possible_hazard");

        (await Execute("record_work_done", new { repairId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PreviewAndExecute_JobIsDone_FinishesTheRepairOnce()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        await Do("complete_work_order", new { workOrderId });

        (await Do("record_work_done", new { repairId, workOrderId })).GetProperty("status").GetString().ShouldBe("work_done");

        // As a repeated delivery does.
        (await Preview("record_work_done", new { repairId, workOrderId })).Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("record_work_done", "repair.has_open_work_orders")]
    public async Task Preview_WithoutAWorkOrderWhileOneIsOpen_ReturnsHasOpenWorkOrders()
    {
        var (repairId, _) = await ReportAndOrder();

        (await Preview("record_work_done", new { repairId })).ShouldFailWith("repair.has_open_work_orders", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("record_work_done", "work_order.not_done")]
    public async Task Preview_JobIsNotDone_ReturnsNotDone()
    {
        var (repairId, workOrderId) = await ReportAndOrder();

        (await Preview("record_work_done", new { repairId, workOrderId })).ShouldFailWith("work_order.not_done", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("record_work_done", "work_order.not_found")]
    public async Task Preview_WorkOrderOfAnotherRepair_ReturnsNotFound()
    {
        var (_, workOrderId) = await ReportAndOrder();

        (await Preview("record_work_done", new { repairId = await ReportAndAssess(), workOrderId })).ShouldFailWith("work_order.not_found", HttpStatusCode.NotFound);
    }
}
