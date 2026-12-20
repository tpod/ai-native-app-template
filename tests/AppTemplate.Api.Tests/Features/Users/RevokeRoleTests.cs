using System.Net;
using AppTemplate.Api.Features.Users;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common.Rules;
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
    public async Task PreviewAndExecute_AdminRoleLeavingTwoAdmins_RevokesItWithoutWarning()
    {
        var bob = Factory.CreateUser("bob", Role.Admin);
        Factory.CreateUser("carol", Role.Admin);

        var (p, e) = await PreviewAndExecute("revoke_role", new { userId = bob, role = "admin" });

        WarningCodesOf(p).ShouldBeEmpty();
        e.ShouldSucceed();
        RolesOf(await GetUser(bob)).ShouldBeEmpty();
    }

    [Fact]
    [Covers("revoke_role", "user.two_admins")]
    [Covers("revoke_role", "rule.acknowledgement_required")]
    public async Task Execute_AdminRoleLeavingOneAdmin_NeedsAcknowledgementAndReason()
    {
        var bob = Factory.CreateUser("bob", Role.Admin);
        var p = await Preview("revoke_role", new { userId = bob, role = "admin" });

        var refused = await Execute("revoke_role", new { userId = bob, role = "admin" }, TokenOf(p));
        var accepted = await Execute(
            "revoke_role", new { userId = bob, role = "admin", acknowledgedRules = new[] { "user.two_admins" } }, TokenOf(p), "bob left");

        WarningCodesOf(p).ShouldBe(["user.two_admins"]);
        refused.ShouldFailWith("rule.acknowledgement_required", HttpStatusCode.Conflict);
        accepted.ShouldSucceed();
        RolesOf(await GetUser(bob)).ShouldBeEmpty();
    }

    [Fact]
    [Covers("revoke_role", "user.own_admin_role")]
    public async Task Execute_OwnAdminRole_NeedsAcknowledgement()
    {
        Factory.CreateUser("bob", Role.Admin);
        Factory.CreateUser("carol", Role.Admin);
        var p = await Preview("revoke_role", new { userId = Factory.AdminId, role = "admin" });

        var refused = await Execute("revoke_role", new { userId = Factory.AdminId, role = "admin" }, TokenOf(p));
        var accepted = await Execute(
            "revoke_role", new { userId = Factory.AdminId, role = "admin", acknowledgedRules = new[] { "user.own_admin_role" } }, TokenOf(p), "handed over");

        WarningCodesOf(p).ShouldBe(["user.own_admin_role"]);
        refused.ShouldFailWith("rule.acknowledgement_required", HttpStatusCode.Conflict);
        accepted.ShouldSucceed();
        RolesOf(ResultOf(accepted)).ShouldBeEmpty();
    }

    [Fact]
    [Covers("revoke_role", "user.admin_by_admin")]
    public async Task Apply_AdminRoleByNonAdmin_IsBlocked()
    {
        var bob = Factory.CreateUser("bob", Role.Admin);
        Factory.CreateUser("carol", Role.Admin);
        var input = new RevokeRoleInput(bob, Role.Admin);

        var result = await AsManagerWhoIsNotAdmin(async ctx =>
        {
            var handler = new RevokeRole();
            return (await handler.Apply((await handler.Load(input, ctx)).AsT0, input, ctx)).Value;
        });

        result.ShouldBeOfType<RuleBlocked>().Findings.Where(f => f.IsBroken).ShouldHaveSingleItem().Rule.Id.ShouldBe("user.admin_by_admin");
        RolesOf(await GetUser(bob)).ShouldBe(["admin"]);
    }

    /// <summary>Nothing changes, so there is nothing to acknowledge.</summary>
    [Fact]
    public async Task Preview_AdminRoleNotHeld_WarnsOnlyThatNothingChanges()
    {
        var bob = Factory.CreateUser("bob", Role.Viewer);

        WarningCodesOf(await Preview("revoke_role", new { userId = bob, role = "admin" })).ShouldBe(["user.unchanged"]);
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
