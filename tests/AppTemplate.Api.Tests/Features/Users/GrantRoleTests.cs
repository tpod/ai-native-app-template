using System.Net;
using AppTemplate.Api.Features.Users;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Users;

public sealed class GrantRoleTests : UserTestBase
{
    [Fact]
    [Covers("grant_role", Case.HappyPath)]
    public async Task PreviewAndExecute_NewRole_AddsItToTheOthers()
    {
        var bob = Factory.CreateUser("bob", Role.Viewer);

        var (p, e) = await PreviewAndExecute("grant_role", new { userId = bob, role = "member" });

        p.ShouldSucceed();
        p.Body.GetProperty("summary").GetString().ShouldBe("Grant the member role to 'bob'.");
        e.ShouldSucceed();
        RolesOf(ResultOf(e)).ShouldBe(["member", "viewer"]);
        RolesOf(await GetUser(bob)).ShouldBe(["member", "viewer"]);
        var row = (await GetUserHistory(bob)).EnumerateArray().ShouldHaveSingleItem();
        row.GetProperty("eventType").GetString().ShouldBe("user.role_granted");
        row.GetProperty("payload").GetProperty("role").GetString().ShouldBe("member");
    }

    [Fact]
    [Covers("grant_role", Case.HappyPath)]
    public async Task PreviewAndExecute_HeldRole_WarnsAndChangesNothing()
    {
        var bob = Factory.CreateUser("bob", Role.Viewer);

        var (p, e) = await PreviewAndExecute("grant_role", new { userId = bob, role = "viewer" });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").GetArrayLength().ShouldBe(0);
        p.Body.GetProperty("warnings").EnumerateArray().ShouldHaveSingleItem().GetProperty("code").GetString().ShouldBe("user.unchanged");
        e.ShouldSucceed();
        RolesOf(ResultOf(e)).ShouldBe(["viewer"]);
        (await GetUserHistory(bob)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("grant_role", "user.not_found")]
    public async Task Preview_UnknownUser_ReturnsNotFound()
        => (await Preview("grant_role", new { userId = Guid.NewGuid(), role = "member" }))
            .ShouldFailWith("user.not_found", HttpStatusCode.NotFound);

    [Fact]
    [Covers("grant_role", "validation.failed")]
    public async Task Preview_EmptyIdAndUndefinedRole_ReturnsBothFieldErrors()
    {
        var p = await Preview("grant_role", new { userId = Guid.Empty, role = 99 });

        p.ShouldHaveFieldError("userId", "user_id.not_empty");
        p.ShouldHaveFieldError("role", "role.enum");
    }

    [Fact]
    [Covers("grant_role", "user.no_self_grant")]
    public async Task Apply_OwnUserByNonAdmin_IsBlocked()
    {
        var result = await AsManagerWhoIsNotAdmin(async ctx =>
        {
            var handler = new GrantRole();
            var input = new GrantRoleInput(ctx.User!.Id.Value, Role.Viewer);
            return (await handler.Apply((await handler.Load(input, ctx)).AsT0, input, ctx)).Value;
        });

        result.ShouldBeOfType<RuleBlocked>().Findings.Where(f => f.IsBroken).ShouldHaveSingleItem().Rule.Id.ShouldBe("user.no_self_grant");
    }

    [Fact]
    [Covers("grant_role", Case.HappyPath)]
    public async Task PreviewAndExecute_OwnUserByAdmin_GrantsIt()
    {
        (await PreviewAndExecute("grant_role", new { userId = Factory.AdminId, role = "member" })).execute.ShouldSucceed();

        RolesOf(await GetUser(Factory.AdminId)).ShouldBe(["admin", "member"]);
    }

    [Fact]
    [Covers("grant_role", "user.admin_by_admin")]
    public async Task Apply_AdminRoleByNonAdmin_IsBlocked()
    {
        var bob = Factory.CreateUser("bob");
        var input = new GrantRoleInput(bob, Role.Admin);

        var result = await AsManagerWhoIsNotAdmin(async ctx =>
        {
            var handler = new GrantRole();
            return (await handler.Apply((await handler.Load(input, ctx)).AsT0, input, ctx)).Value;
        });

        result.ShouldBeOfType<RuleBlocked>().Findings.Where(f => f.IsBroken).ShouldHaveSingleItem().Rule.Id.ShouldBe("user.admin_by_admin");
    }

    [Fact]
    [Covers("grant_role", Case.HappyPath)]
    public async Task PreviewAndExecute_AdminRoleByAdmin_GrantsIt()
    {
        var bob = Factory.CreateUser("bob");

        (await PreviewAndExecute("grant_role", new { userId = bob, role = "admin" })).execute.ShouldSucceed();

        RolesOf(await GetUser(bob)).ShouldBe(["admin"]);
    }

    /// <summary>Whether a grant is to oneself is known before a role is chosen; who may grant admin is not.</summary>
    [Fact]
    public async Task CheckRules_OwnUserByAdmin_IsOkAndAdminRuleDependsOnInput()
    {
        var q = await Query("check_rules", new { aggregateType = "User", aggregateId = Factory.AdminId });

        q.ShouldSucceed();
        q.Body.GetProperty("actions").EnumerateArray()
            .Where(a => a.GetProperty("action").GetString() == "grant_role").ShouldHaveSingleItem()
            .GetProperty("rules").EnumerateArray()
            .Select(r => $"{r.GetProperty("id").GetString()} {r.GetProperty("state").GetString()}")
            .ShouldBe(["user.no_self_grant ok", "user.admin_by_admin depends_on_input"]);
    }

    [Fact]
    public async Task CheckNow_OwnUserByNonAdmin_IsBroken()
    {
        var check = await AsManagerWhoIsNotAdmin(ctx => new GrantRole().CheckNow(ctx.User!.Id.Value, ctx));

        check.ShouldNotBeNull().Findings.Where(f => f.IsBroken).ShouldHaveSingleItem().Rule.Id.ShouldBe("user.no_self_grant");
    }

    [Fact]
    [Covers("grant_role", Case.Stale)]
    public async Task Execute_OtherRoleGrantedSincePreview_ReturnsStaleVersionChanged()
    {
        var bob = Factory.CreateUser("bob");
        var stale = await Preview("grant_role", new { userId = bob, role = "member" });
        (await PreviewAndExecute("grant_role", new { userId = bob, role = "viewer" })).execute.ShouldSucceed();

        var e = await Execute("grant_role", new { userId = bob, role = "member" }, TokenOf(stale));

        e.ShouldFailWith("preview.stale", HttpStatusCode.Conflict);
        StaleReasonOf(e).ShouldBe("version_changed");
        RolesOf(await GetUser(bob)).ShouldBe(["viewer"]);
    }
}
