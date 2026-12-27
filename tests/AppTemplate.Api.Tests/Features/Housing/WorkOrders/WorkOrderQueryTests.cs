using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

public sealed class ListWorkOrdersTests : WorkOrderTestBase
{
    [Fact]
    [Covers("list_work_orders", Case.HappyPath)]
    public async Task List_AsTheContractor_ReturnsOnlyJobsOfTheFirm()
    {
        var (_, mine) = await ReportAndOrder();
        await CreateOrder(await ReportAndAssess(), await CreateInsuredContractor("Sparks Ltd"));
        ItemsOf(await Query("list_work_orders", new { })).Count.ShouldBe(2);
        SignInAs(Rob);

        var row = ItemsOf(await Query("list_work_orders", new { })).ShouldHaveSingleItem();

        row.GetProperty("id").GetGuid().ShouldBe(mine);
        row.GetProperty("homeLabel").GetString().ShouldBe("Flat 12");
        row.GetProperty("contractorName").GetString().ShouldBe("Dampco Ltd");
    }

    [Fact]
    public async Task List_NearestDeadlineFirst_FinishedLast()
    {
        var routine = await CreateOrder(await ReportAndAssess());
        var done = await CreateOrder(await ReportAndAssess("emergency"));
        await Do("complete_work_order", new { workOrderId = done });
        var urgent = await CreateOrder(await ReportAndAssess("emergency"));

        TextsOf(await Query("list_work_orders", new { }), "id").ShouldBe([urgent.ToString(), routine.ToString(), done.ToString()]);
    }

    [Fact]
    public async Task List_Overdue_LeavesOutFinishedJobs()
    {
        var late = await CreateOrder(await ReportAndAssess("emergency"));
        await Do("complete_work_order", new { workOrderId = await CreateOrder(await ReportAndAssess("emergency")) });
        await ReportAndOrder();
        Factory.Time.Advance(TimeSpan.FromHours(24));

        var answer = await Query("list_work_orders", new { deadline = new[] { "overdue" } });

        TextsOf(answer, "id").ShouldBe([late.ToString()]);
    }

    [Fact]
    public async Task List_WithinRepairAndContractor_KeepsOnlyTheirs()
    {
        var (repairId, first) = await ReportAndOrder();
        var sparks = await CreateInsuredContractor("Sparks Ltd");
        var second = await CreateOrder(await ReportAndAssess(), sparks);

        TextsOf(await Query("list_work_orders", new { repairId }), "id").ShouldBe([first.ToString()]);
        TextsOf(await Query("list_work_orders", new { contractorId = sparks }), "id").ShouldBe([second.ToString()]);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("deadline")]
    public async Task List_UnknownFilterValue_ReturnsEnum(string filter)
        => (await Query("list_work_orders", new Dictionary<string, int[]> { [filter] = [9] })).ShouldHaveFieldError($"{filter}[0]", $"{filter}.enum");

    [Fact]
    [Covers("list_work_orders", "validation.failed")]
    public async Task List_PageZero_ReturnsFieldError()
        => (await Query("list_work_orders", new { page = 0 })).ShouldFailWith("validation.failed", HttpStatusCode.UnprocessableEntity);

}

public sealed class GetWorkOrderTests : WorkOrderTestBase
{
    [Fact]
    [Covers("get_work_order", Case.HappyPath)]
    public async Task Get_AsTheContractor_ShowsTheJobAndNothingOfTheTenant()
    {
        var (_, workOrderId) = await ReportAndOrder();
        SignInAs(Rob);

        var order = await GetOrder(workOrderId);

        order.GetProperty("address").GetString().ShouldBe("1 Mill Lane, Leeds");
        order.GetProperty("instructions").GetString().ShouldBe("Treat the mould and seal the window.");
        order.GetProperty("canManage").GetBoolean().ShouldBeFalse();
        var text = order.GetRawText();
        text.ShouldNotContain("tom");
        text.ShouldNotContain("Black spots");
        text.ShouldNotContain(Tom.ToString());
    }

    [Fact]
    [Covers("get_work_order", "work_order.not_found")]
    public async Task Get_Unknown_ReturnsNotFound()
        => (await Query("get_work_order", new { workOrderId = Guid.NewGuid() })).ShouldFailWith("work_order.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("get_work_order", "validation.failed")]
    public async Task Get_EmptyId_ReturnsNotEmpty()
        => (await Query("get_work_order", new { workOrderId = Guid.Empty })).ShouldHaveFieldError("workOrderId", "work_order_id.not_empty");

    /// <summary>An officer of another building and a user of another firm.</summary>
    [Fact]
    [Covers("get_work_order", "auth.record_forbidden")]
    public async Task Everything_AsAnOutsider_ShowsAndChangesNothing()
    {
        var (_, workOrderId) = await ReportAndOrder();
        var olga = await CreateOutsider();
        var sparks = await CreateInsuredContractor("Sparks Ltd");
        SignInAs(Factory.AdminId);
        var sam = await CreateContractorUser("sam", sparks);

        foreach (var outsider in new[] { olga, sam })
        {
            SignInAs(outsider);
            ItemsOf(await Query("list_work_orders", new { })).ShouldBeEmpty();
            (await Query("get_work_order", new { workOrderId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
            (await Preview("plan_visit", new { workOrderId, visitAt = Thursday })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
            (await Preview("complete_work_order", new { workOrderId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
            (await Query("get_history", new { aggregateType = "WorkOrder", aggregateId = workOrderId })).Status.ShouldBe(HttpStatusCode.Forbidden);
        }
    }
}
