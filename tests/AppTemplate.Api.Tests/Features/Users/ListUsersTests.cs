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
    public async Task Query_MixedCaseNames_SortsIgnoringCase()
    {
        Factory.CreateUser("Zoe");
        Factory.CreateUser("bob");
        Factory.CreateUser("Anna");

        var q = await Query("list_users", new { });

        q.ShouldSucceed();
        q.Body.EnumerateArray().Select(u => u.GetProperty("name").GetString()).ShouldBe(["Anna", "bob", TestUsers.AdminName, "Zoe"]);
    }

    [Fact]
    public async Task Query_Viewer_ReturnsForbidden()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        (await Query("list_users", new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }
}
