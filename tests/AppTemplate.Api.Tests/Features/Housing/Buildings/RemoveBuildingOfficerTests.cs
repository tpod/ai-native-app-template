using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class RemoveBuildingOfficerTests : HousingTestBase
{
    [Fact]
    [Covers("remove_building_officer", Case.HappyPath)]
    public async Task PreviewAndExecute_Officer_LosesTheHomesAtOnce()
    {
        var buildingId = await CreateBuilding();
        await AddHome(buildingId);
        var userId = await CreateOfficer("priya", buildingId);
        SignInAs(userId);
        ItemsOf(await Query("list_homes", new { })).Count.ShouldBe(1);
        SignInAs(Factory.AdminId);

        await Do("remove_building_officer", new { buildingId, userId });

        (await Query("get_building", new { buildingId })).Body.GetProperty("officers").GetArrayLength().ShouldBe(0);
        SignInAs(userId);
        ItemsOf(await Query("list_homes", new { })).ShouldBeEmpty();
    }

    [Fact]
    public async Task PreviewAndExecute_ArchivedBuilding_Succeeds()
    {
        var buildingId = await CreateBuilding();
        var userId = await CreateOfficer("priya", buildingId);
        await ArchiveBuilding(buildingId);

        (await Do("remove_building_officer", new { buildingId, userId })).GetProperty("officerIds").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Preview_NotAnOfficer_WarnsAndChangesNothing()
    {
        var p = await Preview("remove_building_officer", new { buildingId = await CreateBuilding(), userId = await CreateOfficer("priya") });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("building.unchanged");
    }

    [Fact]
    [Covers("remove_building_officer", "building.not_found")]
    public async Task Preview_UnknownBuilding_ReturnsNotFound()
        => (await Preview("remove_building_officer", new { buildingId = Guid.NewGuid(), userId = Factory.AdminId }))
            .ShouldFailWith("building.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("remove_building_officer", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("remove_building_officer", new { buildingId = await CreateBuilding(), userId = Guid.NewGuid() }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("remove_building_officer", "validation.failed")]
    public async Task Preview_EmptyBuildingId_ReturnsNotEmpty()
        => (await Preview("remove_building_officer", new { buildingId = Guid.Empty, userId = Factory.AdminId }))
            .ShouldHaveFieldError("buildingId", "building_id.not_empty");

    [Fact]
    [Covers("remove_building_officer", Case.Stale)]
    public async Task Execute_BuildingChangedSincePreview_ReturnsStale()
    {
        var buildingId = await CreateBuilding();
        var input = new { buildingId, userId = await CreateOfficer("priya", buildingId) };
        var p = await Preview("remove_building_officer", input);
        await Do("rename_building", new { buildingId, name = "Old Mill" });

        var e = await Execute("remove_building_officer", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
    }
}
