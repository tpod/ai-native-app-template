using System.Net;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Users;

public sealed class ListUsersTests : UserTestBase
{
    [Fact]
    [Covers("list_users", Case.HappyPath)]
    public async Task Query_SeveralUsers_ListsThemByNameWithRoles()
    {
        Factory.CreateUser("zoe", Role.Viewer, Role.Member);
        Factory.CreateUser("bob");

        var q = await Query("list_users", new { });

        q.ShouldSucceed();
        var users = q.Body.EnumerateArray().ToList();
        users.Select(u => u.GetProperty("name").GetString()).ShouldBe(["bob", TestUsers.AdminName, "zoe"]);
        RolesOf(users[0]).ShouldBeEmpty();
        RolesOf(users[1]).ShouldBe(["admin"]);
        RolesOf(users[2]).ShouldBe(["member", "viewer"]);
    }

    [Fact]
    public async Task Query_Viewer_ReturnsForbidden()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        (await Query("list_users", new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RoleEvents_AreNotWebhookEvents()
    {
        var q = await Query("list_webhook_events", new { });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBeGreaterThan(0);
        q.Body.EnumerateArray().Select(n => n.GetString()!).ShouldNotContain(n => n.StartsWith("user.", StringComparison.Ordinal));
    }
}
