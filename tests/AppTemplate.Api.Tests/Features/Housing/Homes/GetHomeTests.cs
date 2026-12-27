using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

public sealed class GetHomeTests : HousingTestBase
{
    [Fact]
    [Covers("get_home", Case.HappyPath)]
    public async Task Query_OwnBuilding_ReturnsCurrentTenantsFirst()
    {
        var buildingId = await CreateBuilding();
        var homeId = await AddHome(buildingId);
        var (tom, tara) = (CreateTenant("tom"), CreateTenant("tara"));
        await MoveIn(homeId, tara, "2024-05-01");
        await MoveIn(homeId, tom, "2025-01-01");
        await MoveOut(homeId, tom, "2025-06-30");
        SignInAs(await CreateOfficer("priya", buildingId));

        var q = await Query("get_home", new { homeId });

        q.ShouldSucceed();
        q.Body.GetProperty("buildingId").GetGuid().ShouldBe(buildingId);
        q.Body.GetProperty("buildingArchived").GetBoolean().ShouldBeFalse();
        q.Body.GetProperty("canManage").GetBoolean().ShouldBeTrue();
        q.Body.GetProperty("tenancies").EnumerateArray().Select(t => t.GetProperty("tenantName").GetString()).ShouldBe(["tara", "tom"]);
    }

    [Fact]
    public async Task Query_OfficerWhoOnlyLivesThere_MayNotManageIt()
    {
        var homeId = await AddHome(await CreateBuilding());
        SignInAs(await CreateOfficerWhoLivesIn(homeId));

        var q = await Query("get_home", new { homeId });

        q.ShouldSucceed();
        q.Body.GetProperty("canManage").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    [Covers("get_home", "home.not_found")]
    public async Task Query_UnknownHome_ReturnsNotFound()
        => (await Query("get_home", new { homeId = Guid.NewGuid() })).ShouldFailWith("home.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("get_home", "auth.record_forbidden")]
    public async Task Query_BuildingOfAnotherOfficer_IsForbidden()
    {
        var homeId = await AddHome(await CreateBuilding());
        SignInAs(await CreateOfficer("oscar", await CreateBuilding("Abbey Court")));

        (await Query("get_home", new { homeId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("get_home", "validation.failed")]
    public async Task Query_EmptyId_ReturnsNotEmpty()
        => (await Query("get_home", new { homeId = Guid.Empty })).ShouldHaveFieldError("homeId", "home_id.not_empty");
}
