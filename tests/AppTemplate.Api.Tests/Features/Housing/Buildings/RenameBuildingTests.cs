using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class RenameBuildingTests : HousingTestBase
{
    [Fact]
    [Covers("rename_building", Case.HappyPath)]
    public async Task PreviewAndExecute_NewName_Renames()
    {
        var buildingId = await CreateBuilding();

        var (p, e) = await PreviewAndExecute("rename_building", new { buildingId, name = "Old Mill" });

        p.Body.GetProperty("summary").GetString().ShouldBe("Rename building 'Mill House' to 'Old Mill'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("name").GetString().ShouldBe("Old Mill");
        ResultOf(e).GetProperty("version").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Preview_SameName_WarnsAndChangesNothing()
    {
        var p = await Preview("rename_building", new { buildingId = await CreateBuilding(), name = "Mill House" });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings")[0].GetProperty("code").GetString().ShouldBe("building.unchanged");
    }

    [Fact]
    [Covers("rename_building", "building.not_found")]
    public async Task Preview_UnknownBuilding_ReturnsNotFound()
        => (await Preview("rename_building", new { buildingId = Guid.NewGuid(), name = "Old Mill" })).ShouldFailWith("building.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("rename_building", "building.name_taken")]
    public async Task Preview_NameOfAnotherBuilding_ReturnsNameTaken()
    {
        await CreateBuilding("Old Mill");

        (await Preview("rename_building", new { buildingId = await CreateBuilding(), name = "old mill" }))
            .ShouldFailWith("building.name_taken", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("rename_building", "building.archived")]
    public async Task Preview_ArchivedBuilding_ReturnsArchived()
    {
        var buildingId = await CreateBuilding();
        await ArchiveBuilding(buildingId);

        (await Preview("rename_building", new { buildingId, name = "Old Mill" })).ShouldFailWith("building.archived", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("rename_building", "validation.failed")]
    public async Task Preview_101CharName_ReturnsTooLong()
        => (await Preview("rename_building", new { buildingId = Guid.NewGuid(), name = new string('a', 101) }))
            .ShouldHaveFieldError("name", "building_name.too_long");

    [Fact]
    [Covers("rename_building", Case.Stale)]
    public async Task Execute_RenamedSincePreview_ReturnsStale()
    {
        var buildingId = await CreateBuilding();
        var input = new { buildingId, name = "Old Mill" };
        var p = await Preview("rename_building", input);
        await Do("rename_building", new { buildingId, name = "New Mill" });

        var e = await Execute("rename_building", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
    }
}
