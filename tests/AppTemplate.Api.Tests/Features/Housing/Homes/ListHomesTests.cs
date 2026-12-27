using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

public sealed class ListHomesTests : HousingTestBase
{
    [Fact]
    [Covers("list_homes", Case.HappyPath)]
    public async Task Query_OneBuilding_ReturnsItsHomesWithWhoLivesThereNow()
    {
        var mill = await CreateBuilding("Mill House");
        var second = await AddHome(mill, "Flat 2");
        await AddHome(mill, "Flat 1");
        await AddHome(await CreateBuilding("Abbey Court"), "Flat 3");
        var (tom, tara) = (CreateTenant("tom"), CreateTenant("tara"));
        await MoveIn(second, tom);
        await MoveIn(second, tara);
        await MoveOut(second, tom);

        var q = await Query("list_homes", new { buildingId = mill });

        q.ShouldSucceed();
        TextsOf(q, "label").ShouldBe(["Flat 1", "Flat 2"]);
        TextsOf(q, "buildingName").ShouldBe(["Mill House", "Mill House"]);
        q.Body.GetProperty("total").GetInt32().ShouldBe(2);
        ItemsOf(q)[0].GetProperty("tenants").GetArrayLength().ShouldBe(0);
        ItemsOf(q)[1].GetProperty("tenants").EnumerateArray().ShouldHaveSingleItem().GetString().ShouldBe("tara");
    }

    [Fact]
    public async Task Query_Search_MatchesTheLabel()
    {
        var buildingId = await CreateBuilding();
        await AddHome(buildingId, "Flat 1");
        await AddHome(buildingId, "Garden flat");

        TextsOf(await Query("list_homes", new { search = "GARDEN" }), "label").ShouldBe(["Garden flat"]);
    }

    [Fact]
    [Covers("list_homes", "validation.failed")]
    public async Task Query_PageZero_ReturnsOutOfRange()
        => (await Query("list_homes", new { page = 0 })).ShouldHaveFieldError("page", "list.page_out_of_range");
}
