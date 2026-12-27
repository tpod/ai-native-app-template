using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

/// <summary>Priya is an officer of Mill House, Oscar of Abbey Court. Each building has one home.</summary>
public sealed class HomeAccessTests : HousingTestBase
{
    [Fact]
    public async Task OtherOfficer_ListsAndCounts_LeaveTheHomeOut()
    {
        var home = await Arrange();

        var all = await Query("list_homes", new { includeCounts = true });
        TextsOf(all, "buildingName").ShouldBe(["Abbey Court"]);
        all.Body.GetProperty("total").GetInt32().ShouldBe(1);
        (await Query("list_homes", new { buildingId = home.BuildingId })).Body.GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task OtherOfficer_EveryChange_IsForbidden()
    {
        var home = await Arrange();

        (await Preview("move_in_tenant", new { homeId = home.Id, tenantId = CreateTenant("tara"), from = Today })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await Preview("move_out_tenant", new { homeId = home.Id, tenantId = home.TenantId, to = Today })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await Preview("add_home", new { buildingId = home.BuildingId, label = "Flat 9" })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task OtherOfficer_HistoryActivityAndRules_DoNotShowIt()
    {
        var home = await Arrange();
        var record = new { aggregateType = "Home", aggregateId = home.Id };

        (await Query("get_history", record)).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await Query("check_rules", record)).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        var activity = await Query("list_activity", new { aggregateType = new[] { "Home" } });
        activity.ShouldSucceed();
        activity.Body.EnumerateArray().Select(a => a.GetProperty("recordName").GetString()).ShouldBe(["Flat 2, Abbey Court"]);
    }

    [Fact]
    public async Task Tenant_HomeAndHistory_AreForStaff()
    {
        var home = await Arrange();
        SignInAs(home.TenantId);

        (await Query("get_home", new { homeId = home.Id })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        (await Query("get_history", new { aggregateType = "Home", aggregateId = home.Id })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    private async Task<(Guid Id, Guid BuildingId, Guid TenantId)> Arrange()
    {
        var (mill, abbey) = (await CreateBuilding("Mill House"), await CreateBuilding("Abbey Court"));
        await CreateOfficer("priya", mill);
        var oscar = await CreateOfficer("oscar", abbey);
        var homeId = await AddHome(mill, "Flat 1");
        await AddHome(abbey, "Flat 2");
        var tenantId = CreateTenant("tom");
        await MoveIn(homeId, tenantId);
        SignInAs(oscar);
        return (homeId, mill, tenantId);
    }
}
