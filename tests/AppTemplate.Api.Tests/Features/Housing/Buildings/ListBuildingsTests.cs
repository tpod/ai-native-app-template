using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class ListBuildingsTests : HousingTestBase
{
    [Fact]
    [Covers("list_buildings", Case.HappyPath)]
    public async Task Query_Officer_SeesEveryBuildingWithItsNumberOfHomes()
    {
        var mill = await CreateBuilding("Mill House");
        await CreateBuilding("abbey Court");
        await AddHome(mill, "Flat 1");
        await AddHome(mill, "Flat 2");
        SignInAs(await CreateOfficer("priya"));

        var q = await Query("list_buildings", new { });

        q.ShouldSucceed();
        TextsOf(q, "name").ShouldBe(["abbey Court", "Mill House"]);
        ItemsOf(q).ConvertAll(b => b.GetProperty("homeCount").GetInt32()).ShouldBe([0, 2]);
    }

    [Fact]
    public async Task Query_StatusAndCounts_FilterAndCountBoth()
    {
        await CreateBuilding("Mill House");
        await ArchiveBuilding(await CreateBuilding("Abbey Court"));

        var q = await Query("list_buildings", new { status = new[] { "archived" }, includeCounts = true });

        q.ShouldSucceed();
        TextsOf(q, "name").ShouldBe(["Abbey Court"]);
        q.Body.GetProperty("counts").GetProperty("status").GetProperty("active").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Query_Search_LooksInTheAddressToo()
    {
        await CreateBuilding("Mill House");
        await Do("create_building", new { name = "Abbey Court", address = "4 Park Row, York" });

        TextsOf(await Query("list_buildings", new { search = "york" }), "name").ShouldBe(["Abbey Court"]);
    }

    [Fact]
    [Covers("list_buildings", "validation.failed")]
    public async Task Query_UndefinedStatus_ReturnsValidationFailed()
        => (await Query("list_buildings", new { status = new[] { 7 } })).ShouldHaveFieldError("status[0]", "status.enum");
}
