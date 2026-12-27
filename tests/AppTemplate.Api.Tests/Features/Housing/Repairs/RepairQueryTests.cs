using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class ListRepairsTests : RepairTestBase
{
    [Fact]
    [Covers("list_repairs", Case.HappyPath)]
    public async Task Query_Officer_GetsTheNearestDeadlineFirstAndFinishedOnesLast()
    {
        await ReportAndFinish(); // waits for nothing
        await Report(category: "plumbing"); // 19 January
        await Report(category: "gas", immediateDanger: true); // tomorrow

        var q = await Query("list_repairs", new { });

        q.ShouldSucceed();
        TextsOf(q, "category").ShouldBe(["gas", "plumbing", "damp_and_mould"]);
        ItemsOf(q)[0].GetProperty("homeLabel").GetString().ShouldBe("Flat 12");
        TextsOf(await Query("list_repairs", new { descending = true }), "category").ShouldBe(["plumbing", "gas", "damp_and_mould"]);
    }

    [Fact]
    public async Task Query_FindingsDueBeforeTheWork_CountAsTheDeadline()
    {
        var investigated = await Report();
        await Assess(investigated, "possible_hazard");
        await Investigate(investigated); // findings by the 8th, work by the 12th
        await Do("change_setting", new { name = "repair.investigation_days", value = "4", level = "building", scopeId = BuildingId });
        await Report(category: "plumbing"); // the 9th

        TextsOf(await Query("list_repairs", new { }), "category").ShouldBe(["damp_and_mould", "plumbing"]);
    }

    [Fact]
    public async Task Query_Deadline_FiltersAndCountsByTheClock()
    {
        await Report(category: "gas", immediateDanger: true);
        await Report(category: "plumbing");
        await ReportAndFinish();
        Factory.Time.Advance(TimeSpan.FromHours(24));

        var q = await Query("list_repairs", new { deadline = new[] { "overdue" }, includeCounts = true });

        TextsOf(q, "category").ShouldBe(["gas"]);
        var counts = q.Body.GetProperty("counts").GetProperty("deadline");
        counts.GetProperty("overdue").GetInt32().ShouldBe(1);
        counts.GetProperty("upcoming").GetInt32().ShouldBe(1);
        counts.GetProperty("none").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Query_UrgencyAndStatus_Filter()
    {
        await Report(category: "gas");
        await Assess(await Report(category: "heating"), "routine");

        TextsOf(await Query("list_repairs", new { urgency = new[] { "not_assessed" } }), "category").ShouldBe(["gas"]);
        TextsOf(await Query("list_repairs", new { urgency = new[] { "routine" }, status = new[] { "assessed" } }), "category").ShouldBe(["heating"]);
    }

    [Fact]
    public async Task Query_OutsiderAndNextTenant_GetNothing()
    {
        await Report();
        SignInAs(Factory.AdminId);
        await MoveOut(HomeId, Tom, "2026-01-05");
        var tara = CreateTenant("tara");
        await MoveIn(HomeId, tara, "2026-01-05");
        var oscar = await CreateOfficer("oscar", await CreateBuilding("Abbey Court"));

        foreach (var outsider in new[] { tara, oscar })
        {
            SignInAs(outsider);
            (await Query("list_repairs", new { })).Body.GetProperty("total").GetInt32().ShouldBe(0);
        }

        SignInAs(Tom);
        (await Query("list_repairs", new { })).Body.GetProperty("total").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Query_Mine_LeavesOutWhatAnOfficerOnlyManages()
    {
        await Report();
        await ReportAsOfficerOfNoBuilding();

        (await Query("list_repairs", new { mine = true })).Body.GetProperty("total").GetInt32().ShouldBe(1);
        SignInAs(Priya);
        (await Query("list_repairs", new { mine = true })).Body.GetProperty("total").GetInt32().ShouldBe(0);
        (await Query("list_repairs", new { homeId = HomeId })).Body.GetProperty("total").GetInt32().ShouldBe(2);
    }

    [Fact]
    [Covers("list_repairs", "validation.failed")]
    public async Task Query_PageZero_ReturnsOutOfRange()
        => (await Query("list_repairs", new { page = 0 })).ShouldHaveFieldError("page", "list.page_out_of_range");

    [Theory]
    [InlineData("status")]
    [InlineData("urgency")]
    [InlineData("deadline")]
    public async Task Query_UnknownFilterValue_ReturnsEnum(string filter)
        => (await Query("list_repairs", new Dictionary<string, int[]> { [filter] = [9] })).ShouldHaveFieldError($"{filter}[0]", $"{filter}.enum");
}

public sealed class GetRepairTests : RepairTestBase
{
    [Fact]
    [Covers("get_repair", Case.HappyPath)]
    public async Task Query_OfficerAndTenant_SeeItAndOnlyTheOfficerManages()
    {
        var repairId = await Report(healthRisk: true);

        var seen = await GetRepair(repairId);

        seen.GetProperty("homeLabel").GetString().ShouldBe("Flat 12");
        seen.GetProperty("buildingName").GetString().ShouldBe("Mill House");
        seen.GetProperty("description").GetString().ShouldBe("Black spots by the window");
        seen.GetProperty("healthRisk").GetBoolean().ShouldBeTrue();
        seen.GetProperty("canManage").GetBoolean().ShouldBeTrue();
        SignInAs(Tom);
        (await GetRepair(repairId)).GetProperty("canManage").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    [Covers("get_repair", "auth.record_forbidden")]
    public async Task Query_OfficerOfAnotherBuilding_IsForbiddenAlsoItsHistory()
    {
        var repairId = await Report();
        SignInAs(Factory.AdminId);
        SignInAs(await CreateOfficer("oscar", await CreateBuilding("Abbey Court")));

        (await Query("get_repair", new { repairId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await Query("get_history", new { aggregateType = "Repair", aggregateId = repairId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("get_repair", "repair.not_found")]
    public async Task Query_UnknownRepair_ReturnsNotFound()
        => (await Query("get_repair", new { repairId = Guid.NewGuid() })).ShouldFailWith("repair.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("get_repair", "validation.failed")]
    public async Task Query_EmptyId_ReturnsNotEmpty()
        => (await Query("get_repair", new { repairId = Guid.Empty })).ShouldHaveFieldError("repairId", "repair_id.not_empty");
}

/// <summary>An officer changes the periods of their own buildings, and nothing else.</summary>
public sealed class BuildingSettingTests : RepairTestBase
{
    private async Task<ApiResponse> Change(string name, string value, Guid? scopeId)
        => scopeId is { } id
            ? await Preview("change_setting", new { name, value, level = "building", scopeId = id })
            : await Preview("change_setting", new { name, value });

    [Fact]
    public async Task Change_OwnBuilding_IsAllowedAndEveryOtherValueIsNot()
    {
        SignInAs(Factory.AdminId);
        var other = await CreateBuilding("Abbey Court");
        SignInAs(Priya);

        (await Change("repair.investigation_days", "7", BuildingId)).ShouldSucceed();
        (await Change("repair.investigation_days", "7", other)).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await Change("repair.investigation_days", "7", null)).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        (await Change("repair.findings_days", "2", null)).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Change_LongerThanTheLawAllows_IsOutOfRange()
        => (await Change("repair.investigation_days", "11", BuildingId)).ShouldFailWith("setting.out_of_range");
}
