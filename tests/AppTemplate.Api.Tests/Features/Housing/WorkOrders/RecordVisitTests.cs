using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

public sealed class RecordVisitTests : WorkOrderTestBase
{
    [Fact]
    [Covers("record_visit", Case.HappyPath)]
    public async Task PreviewAndExecute_VisitIsPlanned_ShowsItToTheTenant()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });

        await Do("record_visit", new { repairId, workOrderId });

        SignInAs(Tom);
        (await GetRepair(repairId)).GetProperty("nextVisitAt").GetDateTimeOffset().UtcDateTime.ShouldBe(new DateTime(2026, 1, 8, 10, 0, 0));
    }

    /// <summary>The visit of today stays until midnight, because the contractor may be late.</summary>
    [Fact]
    public async Task GetRepair_VisitDayIsOver_ShowsNoNextVisit()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });
        await Do("record_visit", new { repairId, workOrderId });

        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 1, 8, 20, 0, 0, TimeSpan.Zero));
        (await GetRepair(repairId)).GetProperty("nextVisitAt").ValueKind.ShouldBe(JsonValueKind.String);

        Factory.Time.SetUtcNow(new DateTimeOffset(2026, 1, 9, 8, 0, 0, TimeSpan.Zero));
        (await GetRepair(repairId)).GetProperty("nextVisitAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Preview_NothingPlannedOrKnownAlready_ChangesNothing()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        (await Preview("record_visit", new { repairId, workOrderId })).Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });
        await Do("record_visit", new { repairId, workOrderId });

        (await Preview("record_visit", new { repairId, workOrderId })).Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("record_visit", "work_order.not_found")]
    public async Task Preview_WorkOrderOfAnotherRepair_ReturnsNotFound()
    {
        var (_, workOrderId) = await ReportAndOrder();

        (await Preview("record_visit", new { repairId = await ReportAndAssess(), workOrderId })).ShouldFailWith("work_order.not_found", HttpStatusCode.NotFound);
    }

    [Fact]
    [Covers("record_visit", "repair.not_found")]
    public async Task Preview_UnknownRepair_ReturnsNotFound()
        => (await Preview("record_visit", new { repairId = Guid.NewGuid(), workOrderId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("record_visit", "auth.record_forbidden")]
    public async Task Preview_OfficerOfAnotherBuilding_IsForbidden()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        SignInAs(await CreateOutsider());

        (await Preview("record_visit", new { repairId, workOrderId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("record_visit", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("record_visit", new { repairId = Guid.NewGuid(), workOrderId = Guid.Empty })).ShouldHaveFieldError("workOrderId", "work_order_id.not_empty");

    [Fact]
    [Covers("record_visit", Case.Stale)]
    public async Task Execute_VisitMovedSincePreview_ReturnsStale()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });
        var p = await Preview("record_visit", new { repairId, workOrderId });
        await Do("plan_visit", new { workOrderId, visitAt = "2026-01-09T10:00:00Z" });

        (await Execute("record_visit", new { repairId, workOrderId }, TokenOf(p))).ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
    }
}
