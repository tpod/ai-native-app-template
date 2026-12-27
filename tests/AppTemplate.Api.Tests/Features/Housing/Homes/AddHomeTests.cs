using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

public sealed class AddHomeTests : HousingTestBase
{
    [Fact]
    [Covers("add_home", Case.HappyPath)]
    public async Task PreviewAndExecute_OwnBuilding_AddsEmptyHome()
    {
        var buildingId = await CreateBuilding();
        SignInAs(await CreateOfficer("priya", buildingId));

        var (p, e) = await PreviewAndExecute("add_home", new { buildingId, label = "Flat 12" });

        p.Body.GetProperty("summary").GetString().ShouldBe("Add 'Flat 12' to 'Mill House'.");
        e.ShouldSucceed();
        var home = await Query("get_home", new { homeId = ResultOf(e).GetProperty("id").GetGuid() });
        home.ShouldSucceed();
        home.Body.GetProperty("label").GetString().ShouldBe("Flat 12");
        home.Body.GetProperty("buildingName").GetString().ShouldBe("Mill House");
        home.Body.GetProperty("tenancies").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("add_home", "auth.record_forbidden")]
    public async Task Preview_BuildingOfAnotherOfficer_IsForbidden()
    {
        var other = await CreateBuilding("Abbey Court");
        SignInAs(await CreateOfficer("priya", await CreateBuilding()));

        (await Preview("add_home", new { buildingId = other, label = "Flat 1" })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("add_home", "home.label_taken")]
    public async Task Preview_LabelDiffersOnlyByCase_ReturnsLabelTaken()
    {
        var buildingId = await CreateBuilding();
        var existing = await AddHome(buildingId, "Flat 1");

        var p = await Preview("add_home", new { buildingId, label = "FLAT 1" });

        p.ShouldFailWith("home.label_taken", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("existingHomeId").GetGuid().ShouldBe(existing);
    }

    [Fact]
    public async Task PreviewAndExecute_SameLabelInAnotherBuilding_Succeeds()
    {
        await AddHome(await CreateBuilding("Mill House"), "Flat 1");

        await AddHome(await CreateBuilding("Abbey Court"), "Flat 1");
    }

    [Fact]
    [Covers("add_home", "building.not_found")]
    public async Task Preview_UnknownBuilding_ReturnsNotFound()
        => (await Preview("add_home", new { buildingId = Guid.NewGuid(), label = "Flat 1" })).ShouldFailWith("building.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("add_home", "building.archived")]
    public async Task Preview_ArchivedBuilding_ReturnsArchived()
    {
        var buildingId = await CreateBuilding();
        await ArchiveBuilding(buildingId);

        (await Preview("add_home", new { buildingId, label = "Flat 1" })).ShouldFailWith("building.archived", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("add_home", "validation.failed")]
    public async Task Preview_EmptyLabel_ReturnsEmpty()
        => (await Preview("add_home", new { buildingId = Guid.NewGuid(), label = " " })).ShouldHaveFieldError("label", "home_label.empty");

    [Fact]
    [Covers("add_home", Case.Stale)]
    public async Task Execute_BuildingArchivedSincePreview_ReturnsStale()
    {
        var buildingId = await CreateBuilding();
        var input = new { buildingId, label = "Flat 1" };
        var p = await Preview("add_home", input);
        await ArchiveBuilding(buildingId);

        var e = await Execute("add_home", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
    }
}
