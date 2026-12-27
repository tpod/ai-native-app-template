using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class GetBuildingsTests : HousingTestBase
{
    [Fact]
    [Covers("get_buildings", Case.HappyPath)]
    public async Task Query_SomeIds_ReturnsEachAsGetBuildingInTheOrderAsked()
    {
        var mill = await CreateBuilding("Mill House");
        var canal = await CreateBuilding("Canal House");
        await CreateBuilding("Not asked for");
        var priya = await CreateOfficer("priya", mill, canal);
        await CreateOfficer("owen", mill);
        SignInAs(priya);
        await AddHome(mill);
        await AddHome(mill, "Flat 2");

        var many = await Query("get_buildings", new { buildingIds = new[] { mill, Guid.NewGuid(), canal, mill } });

        many.ShouldSucceed();
        many.Body.EnumerateArray().Select(b => b.GetRawText()).ShouldBe([await One(mill), await One(canal)]);
        many.Body[0].GetProperty("homeCount").GetInt32().ShouldBe(2);
        many.Body[0].GetProperty("officers").EnumerateArray().Select(o => o.GetProperty("name").GetString()).ShouldBe(["owen", "priya"]);
        many.Body[1].GetProperty("officers").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    [Covers("get_buildings", "validation.failed")]
    public async Task Query_NoIds_ReturnsEmpty()
        => (await Query("get_buildings", new { buildingIds = Array.Empty<Guid>() })).ShouldHaveFieldError("buildingIds", "building_ids.empty");

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public async Task Query_ManyIds_TakesAtMost100(int count, bool allowed)
    {
        var answer = await Query("get_buildings", new { buildingIds = Enumerable.Range(0, count).Select(_ => Guid.NewGuid()) });

        if (allowed)
        {
            answer.ShouldSucceed();
        }
        else
        {
            answer.ShouldHaveFieldError("buildingIds", "building_ids.too_many");
        }
    }

    private async Task<string> One(Guid buildingId) => (await Query("get_building", new { buildingId })).Body.GetRawText();
}
