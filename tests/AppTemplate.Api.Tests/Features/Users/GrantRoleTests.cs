using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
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
