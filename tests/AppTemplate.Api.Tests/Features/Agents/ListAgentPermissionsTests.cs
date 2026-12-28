using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Agents;

public sealed class ListAgentPermissionsTests : AgentTestBase
{
    [Fact]
    [Covers("list_agent_permissions", Case.HappyPath)]
    public async Task Query_Viewer_OnlyReadPermissions()
    {
        SignInAs(Factory.CreateUser("vera", Role.Viewer));

        var kinds = await Kinds();

        kinds.Keys.ShouldBe(["history.read", "rules.read", "schedule.read", "settings.read"]);
        kinds.Values.ShouldAllBe(kind => kind == "read");
    }

    [Fact]
    public async Task Query_Administrator_LeavesOutWhatOnlyPeopleUse()
    {
        var kinds = await Kinds();

        kinds.ShouldNotContainKey("agents.connect");
        kinds["users.read"].ShouldBe("read"); // also used by one operation for people only
        kinds["users.manage"].ShouldBe("change");
    }

    /// <summary>No action declares it; settings name it as the permission to change them.</summary>
    [Fact]
    public async Task Query_PermissionThatSettingsName_IsChange()
        => (await Kinds())["settings.manage"].ShouldBe("change");

    [Fact]
    public async Task Query_Permission_NamesItsActions()
    {
        var q = await Query("list_agent_permissions", new { });

        var users = q.Body.EnumerateArray().Single(p => p.GetProperty("permission").GetString() == "users.read");
        Strings(users.GetProperty("actions")).ShouldBe(["list_users"]);
    }

    private async Task<SortedDictionary<string, string>> Kinds()
    {
        var q = await Query("list_agent_permissions", new { });
        q.ShouldSucceed();
        return new(
            q.Body.EnumerateArray().ToDictionary(p => p.GetProperty("permission").GetString()!, p => p.GetProperty("kind").GetString()!),
            StringComparer.Ordinal);
    }

    private static List<string?> Strings(JsonElement array) => [.. array.EnumerateArray().Select(e => e.GetString())];
}
