using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Users;

public sealed class RevokeRoleTests : UserTestBase
{
    [Fact]
    [Covers("revoke_role", Case.HappyPath)]
    public async Task PreviewAndExecute_HeldRole_RemovesOnlyThatRole()
    {
        var bob = Factory.CreateUser("bob", Role.Member, Role.Viewer);

        var (p, e) = await PreviewAndExecute("revoke_role", new { userId = bob, role = "member" });

        p.ShouldSucceed();
        p.Body.GetProperty("summary").GetString().ShouldBe("Revoke the member role from 'bob'.");
        e.ShouldSucceed();
        RolesOf(ResultOf(e)).ShouldBe(["viewer"]);
        RolesOf(await GetUser(bob)).ShouldBe(["viewer"]);
        var row = (await GetUserHistory(bob)).EnumerateArray().ShouldHaveSingleItem();
        row.GetProperty("eventType").GetString().ShouldBe("user.role_revoked");
    }

    [Fact]
    [Covers("revoke_role", Case.HappyPath)]
    public async Task PreviewAndExecute_RoleNotHeld_WarnsAndChangesNothing()
    {
        var bob = Factory.CreateUser("bob", Role.Viewer);

        var (p, e) = await PreviewAndExecute("revoke_role", new { userId = bob, role = "member" });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings").EnumerateArray().ShouldHaveSingleItem().GetProperty("code").GetString().ShouldBe("user.unchanged");
        e.ShouldSucceed();
        (await GetUserHistory(bob)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("revoke_role", "user.last_admin")]
    public async Task Preview_AdminRoleOfOnlyAdmin_ReturnsLastAdmin()
    {
        Factory.CreateUser("bob", Role.Member);

        var p = await Preview("revoke_role", new { userId = Factory.AdminId, role = "admin" });

        p.ShouldFailWith("user.last_admin", HttpStatusCode.Conflict);
        p.Body.GetProperty("details").GetProperty("userId").GetGuid().ShouldBe(Factory.AdminId);
    }

    [Fact]
    [Covers("revoke_role", Case.HappyPath)]
    public async Task PreviewAndExecute_AdminRoleWithSecondAdmin_RevokesIt()
    {
        var bob = Factory.CreateUser("bob", Role.Admin);

        (await PreviewAndExecute("revoke_role", new { userId = bob, role = "admin" })).execute.ShouldSucceed();

        RolesOf(await GetUser(bob)).ShouldBeEmpty();
    }

    [Fact]
    [Covers("revoke_role", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("revoke_role", new { userId = Guid.NewGuid(), role = "member" }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("revoke_role", "validation.failed")]
    public async Task Preview_EmptyIdAndUndefinedRole_ReturnsBothFieldErrors()
    {
        var p = await Preview("revoke_role", new { userId = Guid.Empty, role = 99 });

        p.ShouldHaveFieldError("userId", "user_id.not_empty");
        p.ShouldHaveFieldError("role", "role.enum");
    }

    [Fact]
    [Covers("revoke_role", Case.Stale)]
    public async Task Execute_OtherRoleGrantedSincePreview_ReturnsStaleVersionChanged()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        var stale = await Preview("revoke_role", new { userId = bob, role = "member" });
        (await PreviewAndExecute("grant_role", new { userId = bob, role = "viewer" })).execute.ShouldSucceed();

        var e = await Execute("revoke_role", new { userId = bob, role = "member" }, TokenOf(stale));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
        RolesOf(await GetUser(bob)).ShouldBe(["member", "viewer"]);
    }
}
