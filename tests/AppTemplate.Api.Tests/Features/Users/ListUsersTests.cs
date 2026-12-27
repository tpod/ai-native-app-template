using System.Net;
using System.Text.Json;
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
        // Viewer is granted first, so the order below is the enum's and not the order of granting.
        Factory.CreateUser("zoe", Role.Viewer, Role.Member);
        Factory.CreateUser("bob");

        var q = await Query("list_users", new { });

        q.ShouldSucceed();
        q.Body.GetProperty("total").GetInt32().ShouldBe(3);
        var users = ItemsOf(q);
        users.Select(NameOf).ShouldBe(["bob", TestUsers.AdminName, "zoe"]);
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
        ItemsOf(q).Select(NameOf).ShouldBe(["Anna", "bob", TestUsers.AdminName, "Zoe"]);
    }

    [Fact]
    public async Task Query_RoleFilter_ReturnsOnlyHolders()
    {
        Factory.CreateUser("bob", Role.Member);

        var q = await Query("list_users", new { role = new[] { "admin" } });

        q.ShouldSucceed();
        ItemsOf(q).Select(NameOf).ShouldBe([TestUsers.AdminName]);
        q.Body.GetProperty("total").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Query_IncludeCounts_CountsAUserUnderEachRole()
    {
        Factory.CreateUser("zoe", Role.Member, Role.Viewer);
        Factory.CreateUser("bob");

        var q = await Query("list_users", new { includeCounts = true });

        q.ShouldSucceed();
        q.Body.GetProperty("total").GetInt32().ShouldBe(3);
        q.Body.GetProperty("counts").GetProperty("role").EnumerateObject().ToDictionary(c => c.Name, c => c.Value.GetInt32())
            .ShouldBe(new Dictionary<string, int> { ["admin"] = 1, ["member"] = 1, ["viewer"] = 1, ["officer"] = 0, ["tenant"] = 0, ["contractor"] = 0, ["none"] = 1 }, ignoreOrder: true);
    }

    [Theory]
    [InlineData(new[] { "none" }, new[] { "bob", "carl" })]
    [InlineData(new[] { "none", "member" }, new[] { "bob", "carl", "zoe" })]
    public async Task Query_NoneRole_ReturnsUsersWithoutARole(string[] role, string[] names)
    {
        Factory.CreateUser("zoe", Role.Member, Role.Viewer);
        Factory.CreateUser("carl");
        Factory.CreateUser("bob");

        var q = await Query("list_users", new { role });

        q.ShouldSucceed();
        ItemsOf(q).Select(NameOf).ShouldBe(names);
        q.Body.GetProperty("total").GetInt32().ShouldBe(names.Length);
    }

    [Fact]
    public async Task Query_NoneRoleWithSearchAndCounts_CountsFollowTheSearchOnly()
    {
        Factory.CreateUser("bob");
        Factory.CreateUser("bobby", Role.Member);
        Factory.CreateUser("carl");

        var q = await Query("list_users", new { role = new[] { "none" }, search = "bob", includeCounts = true });

        q.ShouldSucceed();
        ItemsOf(q).Select(NameOf).ShouldBe(["bob"]);
        var counts = q.Body.GetProperty("counts").GetProperty("role");
        counts.GetProperty("none").GetInt32().ShouldBe(1);
        counts.GetProperty("member").GetInt32().ShouldBe(1);
        counts.GetProperty("admin").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Query_Search_MatchesPartOfTheName()
    {
        Factory.CreateUser("Roberta");
        Factory.CreateUser("carl");

        var q = await Query("list_users", new { search = "BERT" });

        q.ShouldSucceed();
        ItemsOf(q).Select(NameOf).ShouldBe(["Roberta"]);
    }

    [Fact]
    [Covers("list_users", "validation.failed")]
    public async Task Query_UndefinedRole_ReturnsValidationFailed()
        => (await Query("list_users", new { role = new[] { 9 } })).ShouldHaveFieldError("role[0]", "role.enum");

    [Fact]
    public async Task Query_Viewer_ReturnsForbidden()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        (await Query("list_users", new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    private static List<JsonElement> ItemsOf(ApiResponse query) => [.. query.Body.GetProperty("items").EnumerateArray()];

    private static string? NameOf(JsonElement user) => user.GetProperty("name").GetString();
}
