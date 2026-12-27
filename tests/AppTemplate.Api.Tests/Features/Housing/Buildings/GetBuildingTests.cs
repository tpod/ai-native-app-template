using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class GetBuildingTests : HousingTestBase
{
    [Fact]
    [Covers("get_building", Case.HappyPath)]
    public async Task Query_ExistingBuilding_ReturnsOfficersByNameAndHomeCount()
    {
        var buildingId = await CreateBuilding();
        await AddHome(buildingId);
        await CreateOfficer("sam", buildingId);
        await CreateOfficer("priya", buildingId);

        var q = await Query("get_building", new { buildingId });

        q.ShouldSucceed();
        q.Body.GetProperty("name").GetString().ShouldBe("Mill House");
        q.Body.GetProperty("homeCount").GetInt32().ShouldBe(1);
        q.Body.GetProperty("officers").EnumerateArray().Select(o => o.GetProperty("name").GetString()).ShouldBe(["priya", "sam"]);
    }

    [Fact]
    [Covers("get_building", "building.not_found")]
    public async Task Query_UnknownBuilding_ReturnsNotFound()
        => (await Query("get_building", new { buildingId = Guid.NewGuid() })).ShouldFailWith("building.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("get_building", "validation.failed")]
    public async Task Query_EmptyId_ReturnsNotEmpty()
        => (await Query("get_building", new { buildingId = Guid.Empty })).ShouldHaveFieldError("buildingId", "building_id.not_empty");
}
