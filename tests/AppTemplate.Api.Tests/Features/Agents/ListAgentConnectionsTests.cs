using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Agents;

public sealed class ListAgentConnectionsTests : AgentTestBase
{
    [Fact]
    [Covers("list_agent_connections", Case.HappyPath)]
    public async Task Query_OwnAgents_ShowsLimits()
    {
        await Connect("Laptop", "users.read", "settings.read");

        var agent = (await ListOwn()).ShouldHaveSingleItem();

        agent.GetProperty("permissions").EnumerateArray().Select(p => p.GetString()).ShouldBe(["settings.read", "users.read"]);
        agent.GetProperty("lastDay").GetString().ShouldBe(LastDay);
        agent.GetProperty("status").GetString().ShouldBe("active");
        agent.GetProperty("lastUsedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_Administrator_LeavesOutOthers()
    {
        SignInAs(Factory.CreateUser("mia", Role.Member));
        await Connect("Mia's laptop");
        SignInAs(Factory.AdminId);

        (await ListOwn()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Query_AfterLastDay_StatusIsEnded()
    {
        await Connect("Laptop");

        SetClock("2026-03-31T22:59:00Z"); // before midnight in London too, the time zone of the example
        (await ListOwn()).ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("active");
        SetClock("2026-04-01T00:00:00Z");
        (await ListOwn()).ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("ended");
    }

    [Fact]
    public async Task Query_SearchAndSort_FollowInput()
    {
        await Connect("Beta laptop");
        await Connect("alpha laptop"); // sorts by letter, not by case
        await Connect("Phone");

        var q = await Query("list_agent_connections", new { search = "LAP", sort = "name", descending = true });

        q.Body.GetProperty("items").EnumerateArray().Select(a => a.GetProperty("name").GetString()).ShouldBe(["Beta laptop", "alpha laptop"]);
    }

    /// <summary>A later version of the app can drop a permission that old connections still hold.</summary>
    [Fact]
    public async Task Query_StoredPermissionUnknownNow_StillLists()
    {
        await WithDb(async db =>
        {
            var today = new DateOnly(2026, 1, 1);
            db.AgentConnections.Add(AgentConnection.Create(
                AgentConnectionId.From(Guid.NewGuid()), UserId.From(Factory.AdminId), AgentName.Create("Old").AsT0,
                AgentPermissions.Create(["legacy.read"]).AsT0, today, today, new HashSet<string> { "legacy.read" }).AsT0);
            return await db.SaveChangesAsync(Ct);
        });

        (await ListOwn()).ShouldHaveSingleItem().GetProperty("permissions")[0].GetString().ShouldBe("legacy.read");
    }

    [Fact]
    [Covers("list_agent_connections", "validation.failed")]
    public async Task Query_PageZero_ReturnsValidationFailed()
        => (await Query("list_agent_connections", new { page = 0 })).ShouldHaveFieldError("page", "list.page_out_of_range");
}
