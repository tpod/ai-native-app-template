using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

public sealed class MoveInTenantTests : HousingTestBase
{
    [Fact]
    [Covers("move_in_tenant", Case.HappyPath)]
    public async Task PreviewAndExecute_Tenant_LivesThereAndSeesTheHome()
    {
        var buildingId = await CreateBuilding();
        var homeId = await AddHome(buildingId);
        var tenantId = CreateTenant("tom");
        SignInAs(await CreateOfficer("priya", buildingId));

        var (p, e) = await PreviewAndExecute("move_in_tenant", new { homeId, tenantId, from = "2025-12-24" });

        p.Body.GetProperty("summary").GetString().ShouldBe("Move 'tom' into 'Flat 1', 'Mill House'.");
        e.ShouldSucceed();
        var tenancy = (await Query("get_home", new { homeId })).Body.GetProperty("tenancies").EnumerateArray().ShouldHaveSingleItem();
        tenancy.GetProperty("tenantName").GetString().ShouldBe("tom");
        tenancy.GetProperty("from").GetString().ShouldBe("2025-12-24");
        tenancy.GetProperty("to").GetString().ShouldBeNull();
        SignInAs(tenantId);
        (await Query("list_my_homes", new { })).Body.EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(homeId);
    }

    [Fact]
    [Covers("move_in_tenant", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyLivesThere_IsForbidden()
    {
        var homeId = await AddHome(await CreateBuilding());
        var priya = await CreateOfficerWhoLivesIn(homeId);
        var tenantId = CreateTenant("tom");
        SignInAs(priya);

        (await Preview("move_in_tenant", new { homeId, tenantId, from = Today })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("move_in_tenant", "user.role_missing")]
    public async Task Preview_UserWithoutTheRole_ReturnsRoleMissing()
        => (await Preview("move_in_tenant", new { homeId = await AddHome(await CreateBuilding()), tenantId = Factory.AdminId, from = Today }))
            .ShouldFailWith("user.role_missing", HttpStatusCode.Conflict);

    [Fact]
    [Covers("move_in_tenant", "home.already_tenant")]
    public async Task Preview_LivesThereAlready_ReturnsAlreadyTenant()
    {
        var homeId = await AddHome(await CreateBuilding());
        var tenantId = CreateTenant("tom");
        await MoveIn(homeId, tenantId);

        (await Preview("move_in_tenant", new { homeId, tenantId, from = Today })).ShouldFailWith("home.already_tenant", HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task PreviewAndExecute_FormerTenant_GetsASecondTenancy()
    {
        var homeId = await AddHome(await CreateBuilding());
        var tenantId = CreateTenant("tom");
        await MoveIn(homeId, tenantId, "2025-01-01");
        await MoveOut(homeId, tenantId, "2025-06-30");

        await MoveIn(homeId, tenantId);

        (await Query("get_home", new { homeId })).Body.GetProperty("tenancies").EnumerateArray()
            .Select(t => t.GetProperty("from").GetString()).ShouldBe([Today, "2025-01-01"]);
    }

    [Fact]
    [Covers("move_in_tenant", "home.date_in_future")]
    public async Task Preview_Tomorrow_ReturnsDateInFuture()
        => (await Preview("move_in_tenant", new { homeId = await AddHome(await CreateBuilding()), tenantId = CreateTenant("tom"), from = Tomorrow }))
            .ShouldFailWith("home.date_in_future", HttpStatusCode.Conflict);

    [Fact]
    [Covers("move_in_tenant", "home.not_found")]
    public async Task Preview_UnknownHome_ReturnsNotFound()
        => (await Preview("move_in_tenant", new { homeId = Guid.NewGuid(), tenantId = Factory.AdminId, from = Today }))
            .ShouldFailWith("home.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("move_in_tenant", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("move_in_tenant", new { homeId = await AddHome(await CreateBuilding()), tenantId = Guid.NewGuid(), from = Today }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("move_in_tenant", "building.archived")]
    public async Task Preview_ArchivedBuilding_ReturnsArchived()
    {
        var buildingId = await CreateBuilding();
        var homeId = await AddHome(buildingId);
        await ArchiveBuilding(buildingId);

        (await Preview("move_in_tenant", new { homeId, tenantId = CreateTenant("tom"), from = Today })).ShouldFailWith("building.archived", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("move_in_tenant", "validation.failed")]
    public async Task Preview_EmptyTenantId_ReturnsNotEmpty()
        => (await Preview("move_in_tenant", new { homeId = Guid.NewGuid(), tenantId = Guid.Empty, from = Today }))
            .ShouldHaveFieldError("tenantId", "tenant_id.not_empty");

    [Fact]
    [Covers("move_in_tenant", Case.Stale)]
    public async Task Execute_SomeoneElseMovedInSincePreview_ReturnsStale()
    {
        var homeId = await AddHome(await CreateBuilding());
        var input = new { homeId, tenantId = CreateTenant("tom"), from = Today };
        var p = await Preview("move_in_tenant", input);
        await MoveIn(homeId, CreateTenant("tara"));

        var e = await Execute("move_in_tenant", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
    }
}
