using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Homes;

public sealed class MoveOutTenantTests : HousingTestBase
{
    [Fact]
    [Covers("move_out_tenant", Case.HappyPath)]
    public async Task PreviewAndExecute_OneOfTwoTenants_OnlyThatOneLosesTheHome()
    {
        var homeId = await AddHome(await CreateBuilding());
        var (tom, tara) = (CreateTenant("tom"), CreateTenant("tara"));
        await MoveIn(homeId, tom, "2025-01-01");
        await MoveIn(homeId, tara, "2025-01-01");

        var (p, e) = await PreviewAndExecute("move_out_tenant", new { homeId, tenantId = tom, to = "2025-12-31" });

        p.Body.GetProperty("summary").GetString().ShouldBe("Move 'tom' out of 'Flat 1'.");
        e.ShouldSucceed();
        ResultOf(e).GetProperty("currentTenantIds").EnumerateArray().ShouldHaveSingleItem().GetGuid().ShouldBe(tara);
        var former = (await Query("get_home", new { homeId })).Body.GetProperty("tenancies")[1];
        former.GetProperty("tenantName").GetString().ShouldBe("tom");
        former.GetProperty("to").GetString().ShouldBe("2025-12-31");
        SignInAs(tom);
        (await Query("list_my_homes", new { })).Body.GetArrayLength().ShouldBe(0);
        SignInAs(tara);
        (await Query("list_my_homes", new { })).Body.GetArrayLength().ShouldBe(1);
    }

    [Fact]
    [Covers("move_out_tenant", "auth.record_forbidden")]
    public async Task Preview_OfficerWhoOnlyLivesThere_IsForbidden()
    {
        var homeId = await AddHome(await CreateBuilding());
        var priya = await CreateOfficerWhoLivesIn(homeId);
        SignInAs(priya);

        (await Preview("move_out_tenant", new { homeId, tenantId = priya, to = Today })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    [Covers("move_out_tenant", "home.not_a_tenant")]
    public async Task Preview_DoesNotLiveThere_ReturnsNotATenant()
        => (await Preview("move_out_tenant", new { homeId = await AddHome(await CreateBuilding()), tenantId = CreateTenant("tom"), to = Today }))
            .ShouldFailWith("home.not_a_tenant", HttpStatusCode.Conflict);

    [Fact]
    [Covers("move_out_tenant", "home.date_in_future")]
    public async Task Preview_Tomorrow_ReturnsDateInFuture()
    {
        var (homeId, tenantId) = await ArrangeTenant();

        (await Preview("move_out_tenant", new { homeId, tenantId, to = Tomorrow })).ShouldFailWith("home.date_in_future", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("move_out_tenant", "home.ends_before_start")]
    public async Task Preview_BeforeMoveIn_ReturnsEndsBeforeStart()
    {
        var (homeId, tenantId) = await ArrangeTenant();

        (await Preview("move_out_tenant", new { homeId, tenantId, to = "2025-12-31" })).ShouldFailWith("home.ends_before_start", HttpStatusCode.Conflict);
    }

    [Fact]
    [Covers("move_out_tenant", "home.not_found")]
    public async Task Preview_UnknownHome_ReturnsNotFound()
        => (await Preview("move_out_tenant", new { homeId = Guid.NewGuid(), tenantId = Factory.AdminId, to = Today }))
            .ShouldFailWith("home.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("move_out_tenant", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("move_out_tenant", new { homeId = await AddHome(await CreateBuilding()), tenantId = Guid.NewGuid(), to = Today }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("move_out_tenant", "validation.failed")]
    public async Task Preview_EmptyHomeId_ReturnsNotEmpty()
        => (await Preview("move_out_tenant", new { homeId = Guid.Empty, tenantId = Factory.AdminId, to = Today }))
            .ShouldHaveFieldError("homeId", "home_id.not_empty");

    [Fact]
    [Covers("move_out_tenant", Case.Stale)]
    public async Task Execute_MovedOutSincePreview_ReturnsStale()
    {
        var (homeId, tenantId) = await ArrangeTenant();
        var input = new { homeId, tenantId, to = Today };
        var p = await Preview("move_out_tenant", input);
        await MoveOut(homeId, tenantId);

        var e = await Execute("move_out_tenant", input, TokenOf(p));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
    }

    private async Task<(Guid HomeId, Guid TenantId)> ArrangeTenant()
    {
        var homeId = await AddHome(await CreateBuilding());
        var tenantId = CreateTenant("tom");
        await MoveIn(homeId, tenantId);
        return (homeId, tenantId);
    }
}
