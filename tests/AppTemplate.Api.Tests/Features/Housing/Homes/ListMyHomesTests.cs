using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

public sealed class ListMyHomesTests : HousingTestBase
{
    [Fact]
    [Covers("list_my_homes", Case.HappyPath)]
    public async Task Query_Tenant_ReturnsOnlyHomesTheyLiveInNow()
    {
        var buildingId = await CreateBuilding();
        var (first, second, former) = (await AddHome(buildingId, "Flat 1"), await AddHome(buildingId, "Flat 2"), await AddHome(buildingId, "Flat 3"));
        var (tom, tara) = (CreateTenant("tom"), CreateTenant("tara"));
        await MoveIn(first, tom);
        await MoveIn(second, tara);
        await MoveIn(former, tom);
        await MoveOut(former, tom);
        SignInAs(tom);

        var q = await Query("list_my_homes", new { });

        q.ShouldSucceed();
        var home = q.Body.EnumerateArray().ShouldHaveSingleItem();
        home.GetProperty("id").GetGuid().ShouldBe(first);
        home.GetProperty("label").GetString().ShouldBe("Flat 1");
        home.GetProperty("buildingName").GetString().ShouldBe("Mill House");
        home.GetProperty("address").GetString().ShouldBe("1 Mill Lane, Leeds");
    }
}
