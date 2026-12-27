using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class CreateBuildingTests : HousingTestBase
{
    [Fact]
    [Covers("create_building", Case.HappyPath)]
    public async Task PreviewAndExecute_NewName_CreatesActiveBuilding()
    {
        var (p, e) = await PreviewAndExecute("create_building", new { name = " Mill House ", address = "1 Mill Lane" });

        p.Body.GetProperty("summary").GetString().ShouldBe("Create building 'Mill House'.");
        e.ShouldSucceed();
        var building = await Query("get_building", new { buildingId = ResultOf(e).GetProperty("id").GetGuid() });
        building.ShouldSucceed();
        building.Body.GetProperty("name").GetString().ShouldBe("Mill House");
        building.Body.GetProperty("address").GetString().ShouldBe("1 Mill Lane");
        building.Body.GetProperty("status").GetString().ShouldBe("active");
        building.Body.GetProperty("officers").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("create_building", "building.name_taken")]
    public async Task Preview_NameDiffersOnlyByCase_ReturnsNameTaken()
    {
        var existing = await CreateBuilding("Mill House");

        var p = await Preview("create_building", new { name = "MILL house", address = "2 Mill Lane" });

        p.ShouldFailWith("building.name_taken", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("existingBuildingId").GetGuid().ShouldBe(existing);
    }

    [Fact]
    public async Task PreviewAndExecute_NameOfArchivedBuilding_Succeeds()
    {
        await ArchiveBuilding(await CreateBuilding("Mill House"));

        await CreateBuilding("Mill House");
    }

    [Theory]
    [Covers("create_building", "validation.failed")]
    [InlineData("", "1 Mill Lane", "name", "building_name.empty")]
    [InlineData("Mill\0House", "1 Mill Lane", "name", "building_name.invalid_character")]
    [InlineData("Mill House", " ", "address", "building_address.empty")]
    public async Task Preview_BadText_ReturnsFieldError(string name, string address, string field, string code)
        => (await Preview("create_building", new { name, address })).ShouldHaveFieldError(field, code);

    [Fact]
    [Covers("create_building", Case.Stale)]
    public async Task Execute_SameNameCreatedSincePreview_ReturnsStale()
    {
        var input = new { name = "Mill House", address = "1 Mill Lane" };
        var p = await Preview("create_building", input);
        await CreateBuilding("Mill House");

        var e = await Execute("create_building", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
    }

    [Fact]
    public async Task Preview_Officer_IsForbidden()
    {
        SignInAs(await CreateOfficer("priya"));

        (await Preview("create_building", new { name = "Mill House", address = "1 Mill Lane" })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }
}
