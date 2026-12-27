using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Buildings;

public sealed class ArchiveBuildingTests : HousingTestBase
{
    [Fact]
    [Covers("archive_building", Case.HappyPath)]
    public async Task PreviewAndExecute_FormerTenantsOnly_Archives()
    {
        var buildingId = await CreateBuilding();
        var homeId = await AddHome(buildingId);
        var tenantId = CreateTenant("tom");
        await MoveIn(homeId, tenantId);
        await MoveOut(homeId, tenantId);

        var result = await Do("archive_building", new { buildingId });

        result.GetProperty("status").GetString().ShouldBe("archived");
    }

    [Fact]
    [Covers("archive_building", "building.in_use")]
    public async Task Preview_SomeoneLivesThere_ReturnsInUse()
    {
        var buildingId = await CreateBuilding();
        await AddHome(buildingId, "Flat 1");
        var homeId = await AddHome(buildingId, "Flat 2");
        await MoveIn(homeId, CreateTenant("tom"));
        await MoveIn(homeId, CreateTenant("tara"));

        var p = await Preview("archive_building", new { buildingId });

        p.ShouldFailWith("building.in_use", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("homesWithTenants").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Preview_RepairIsOpenInAnEmptyHome_ReturnsInUseUntilItIsCancelled()
    {
        var buildingId = await CreateBuilding();
        var homeId = await AddHome(buildingId);
        var tenantId = CreateTenant("tom");
        await MoveIn(homeId, tenantId);
        SignInAs(tenantId);
        var repairId = (await Do("report_repair", new { homeId, category = "heating", description = "Cold radiator" })).GetProperty("id").GetGuid();
        SignInAs(Factory.AdminId);
        await MoveOut(homeId, tenantId);

        var p = await Preview("archive_building", new { buildingId });

        p.ShouldFailWith("building.in_use", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("openRepairs").GetInt32().ShouldBe(1);
        await Do("cancel_repair", new { repairId });
        (await Preview("archive_building", new { buildingId })).ShouldSucceed();
    }

    [Fact]
    [Covers("archive_building", "building.archived")]
    public async Task Preview_AlreadyArchived_ReturnsArchived()
    {
        var buildingId = await CreateBuilding();
        await ArchiveBuilding(buildingId);

        (await Preview("archive_building", new { buildingId })).ShouldFailWith("building.archived", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("archive_building", "building.not_found")]
    public async Task Preview_UnknownBuilding_ReturnsNotFound()
        => (await Preview("archive_building", new { buildingId = Guid.NewGuid() })).ShouldFailWith("building.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("archive_building", "validation.failed")]
    public async Task Preview_EmptyId_ReturnsNotEmpty()
        => (await Preview("archive_building", new { buildingId = Guid.Empty })).ShouldHaveFieldError("buildingId", "building_id.not_empty");

    [Fact]
    [Covers("archive_building", Case.Stale)]
    public async Task Execute_TenantMovedInSincePreview_ReturnsStale()
    {
        var buildingId = await CreateBuilding();
        var homeId = await AddHome(buildingId);
        var p = await Preview("archive_building", new { buildingId });
        await MoveIn(homeId, CreateTenant("tom"));

        var e = await Execute("archive_building", new { buildingId }, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("domain_error");
    }
}
