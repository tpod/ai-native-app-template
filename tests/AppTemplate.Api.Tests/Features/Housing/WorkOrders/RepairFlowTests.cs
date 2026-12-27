using System.Net;
using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using ModelContextProtocol.Protocol;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.WorkOrders;

/// <summary>What happens across the records of the example when events are delivered.</summary>
public sealed class RepairFlowTests : WorkOrderTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Flow_FromReportToClosed_FollowsTheContractor()
    {
        var repairId = await Report(healthRisk: true);
        await Assess(repairId, "possible_hazard");
        await Investigate(repairId);
        await Do("send_findings", new { repairId });
        var workOrderId = await CreateOrder(repairId);

        SignInAs(Rob);
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });
        await DrainOutboxAsync();
        SignInAs(Tom);
        (await GetRepair(repairId)).GetProperty("nextVisitAt").GetDateTimeOffset().UtcDateTime.ShouldBe(new DateTime(2026, 1, 8, 10, 0, 0));

        SignInAs(Rob);
        await Do("complete_work_order", new { workOrderId });
        await DrainOutboxAsync();
        SignInAs(Tom);
        var done = await GetRepair(repairId);
        done.GetProperty("status").GetString().ShouldBe("work_done");
        done.GetProperty("nextVisitAt").ValueKind.ShouldBe(JsonValueKind.Null);
        await Do("confirm_repair", new { repairId });

        SignInAs(Priya);
        await Do("close_repair", new { repairId });
        (await GetRepair(repairId)).GetProperty("status").GetString().ShouldBe("closed");
    }

    [Fact]
    public async Task Complete_ByTheContractor_IsTheCauseOfTheChangeOfTheRepair()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        SignInAs(Rob);
        await Do("complete_work_order", new { workOrderId });
        await DrainOutboxAsync();
        SignInAs(Priya);

        var history = await Query("get_history", new { aggregateType = "Repair", aggregateId = repairId, newestFirst = true });

        history.ShouldSucceed();
        var workDone = history.Body.EnumerateArray().Single(e => e.GetProperty("eventType").GetString() == "repair.work_done");
        workDone.GetProperty("userId").ValueKind.ShouldBe(JsonValueKind.Null);
        workDone.GetProperty("cause").GetProperty("kind").GetString().ShouldBe("event");
        workDone.GetProperty("setOffBy").GetRawText().ShouldContain("rob");
    }

    [Fact]
    public async Task Complete_OneOfTwoJobs_KeepsTheRepairOpen()
    {
        var (repairId, first) = await ReportAndOrder();
        var second = await CreateOrder(repairId);
        await Do("complete_work_order", new { workOrderId = first });
        await DrainOutboxAsync();
        (await GetRepair(repairId)).GetProperty("status").GetString().ShouldBe("assessed");

        await Do("complete_work_order", new { workOrderId = second });
        await DrainOutboxAsync();

        (await GetRepair(repairId)).GetProperty("status").GetString().ShouldBe("work_done");
    }

    [Fact]
    public async Task Assess_Again_MovesTheDeadlineOfTheOpenJobs()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        await DrainOutboxAsync();

        var repair = await Assess(repairId, "emergency");
        await DrainOutboxAsync();

        var order = await GetOrder(workOrderId);
        order.GetProperty("dueAt").GetDateTimeOffset().ShouldBe(repair.GetProperty("dueAt").GetDateTimeOffset());
        order.GetProperty("dueOn").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Answers_ToTheTenant_NeverHoldTheCostOrTheContractor()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        await Do("plan_visit", new { workOrderId, visitAt = Thursday });
        await DrainOutboxAsync();
        SignInAs(Tom);

        ApiResponse[] answers =
        [
            await Query("get_repair", new { repairId }),
            await Query("list_repairs", new { }),
            await Query("list_my_homes", new { }),
        ];

        foreach (var answer in answers)
        {
            answer.ShouldSucceed();
            var text = answer.Body.GetRawText();
            text.ShouldNotContain("420");
            text.ShouldNotContain("estimate");
            text.ShouldNotContain("Dampco");
        }

        (await Query("list_work_orders", new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        (await Query("get_work_order", new { workOrderId })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    /// <summary>The building level exists for the cost limit, and still only an administrator sets it.</summary>
    [Fact]
    public async Task Settings_AsAnOfficer_ChangeTheNoticeAndNotTheCostLimit()
    {
        (await Preview("change_setting", new { name = "work_order.notice_hours", value = "48", level = "building", scopeId = BuildingId })).ShouldSucceed();
        (await Preview("change_setting", new { name = "work_order.cost_limit", value = "900", level = "building", scopeId = BuildingId }))
            .ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        (await Preview("change_setting", new { name = "contractor.open_job_limit", value = "20", level = "contractor", scopeId = ContractorId }))
            .ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Setting_LowerJobLimit_SaysHowManyContractorsAreAboveIt()
    {
        var repairId = await ReportAndAssess();
        await CreateOrder(repairId);
        await CreateOrder(repairId);
        SignInAs(Factory.AdminId);

        var p = await Preview("change_setting", new { name = "contractor.open_job_limit", value = "1" });

        p.ShouldSucceed();
        p.Body.GetProperty("summary").GetString()!.ShouldContain("1 contractor already has more than 1 open jobs.");
    }

    /// <summary>An agent that works for the officer: "there is a smell of gas in Flat 12".</summary>
    [Fact]
    public async Task Mcp_GasSmell_AgentIsStoppedByTheRuleAndPicksAnotherContractor()
    {
        var sparks = await CreateInsuredContractor("Aardvark Ltd");
        await using var client = await ConnectMcpAsync();
        var reported = await Run("report_repair", new()
        {
            ["homeId"] = HomeId, ["category"] = "gas", ["description"] = "Smell of gas in the kitchen", ["immediateDanger"] = true, ["tenantId"] = Tom,
        });
        var repairId = reported.GetProperty("id").GetGuid();
        await Run("assess_repair", new() { ["repairId"] = repairId, ["urgency"] = "emergency" });
        Dictionary<string, object?> order = new()
        {
            ["repairId"] = repairId, ["contractorId"] = sparks, ["instructions"] = "Find the leak and make it safe.", ["estimate"] = 300,
        };

        var blocked = await client.CallToolAsync("preview_create_work_order", order, cancellationToken: Ct);

        blocked.IsError.ShouldBe(true);
        var rule = Json(blocked).GetProperty("details").GetProperty("rules").EnumerateArray().ShouldHaveSingleItem();
        rule.GetProperty("id").GetString().ShouldBe("contractor.gas_registration");
        rule.GetRawText().ShouldContain("Gas Safety (Installation and Use) Regulations 1998");

        var contractors = Json(await client.CallToolAsync("list_contractors", new Dictionary<string, object?>(), cancellationToken: Ct));
        var registered = contractors.GetProperty("items").EnumerateArray().Single(c => c.GetProperty("gasRegisteredUntil").ValueKind == JsonValueKind.String);
        order["contractorId"] = registered.GetProperty("id").GetGuid();
        (await Run("create_work_order", order)).GetProperty("gasWork").GetBoolean().ShouldBeTrue();

        async Task<JsonElement> Run(string tool, Dictionary<string, object?> input)
        {
            var preview = await client.CallToolAsync($"preview_{tool}", input, cancellationToken: Ct);
            preview.IsError.ShouldNotBe(true, Json(preview).GetRawText());
            var token = Json(preview).GetProperty("previewToken").GetString();
            var execute = await client.CallToolAsync(tool, new Dictionary<string, object?>(input) { ["previewToken"] = token }, cancellationToken: Ct);
            execute.IsError.ShouldNotBe(true, Json(execute).GetRawText());
            return Json(execute).GetProperty("result");
        }

        static JsonElement Json(CallToolResult result) => JsonSerializer.SerializeToElement(result.StructuredContent);
    }
}
