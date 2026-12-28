using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Tests.Infrastructure;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Agents;

/// <summary>History says which agent made a change, and for whom.</summary>
public sealed class AgentHistoryTests : AgentTestBase
{
    [Fact]
    public async Task GetHistory_ChangeByAgent_NamesAgentAndUser()
    {
        var (id, token) = await Connect("Laptop", "users.manage");
        using var agent = AgentClient(token);
        var user = await Register(agent, "bob");

        var change = await FirstChange(user);

        change.GetProperty("agentConnectionId").GetGuid().ShouldBe(id);
        change.GetProperty("agentName").GetString().ShouldBe("Laptop");
        change.GetProperty("userId").GetGuid().ShouldBe(Factory.AdminId);
        change.GetProperty("userName").GetString().ShouldBe(TestUsers.AdminName);
    }

    [Fact]
    public async Task GetHistory_AgentRenamedAndDisconnected_ShowsItsLastName()
    {
        var (id, token) = await Connect("Laptop", "users.manage");
        using var agent = AgentClient(token);
        var user = await Register(agent, "bob");
        (await PreviewAndExecute("update_agent_connection", new { connectionId = id, name = "Desktop", permissions = new[] { "users.manage" } }))
            .execute.ShouldSucceed();
        await Disconnect(id);

        (await FirstChange(user)).GetProperty("agentName").GetString().ShouldBe("Desktop");
    }

    [Fact]
    public async Task GetHistory_ChangeByPerson_HasNoAgent()
    {
        var user = await Register(Client, "bob");

        var change = await FirstChange(user);

        change.GetProperty("agentConnectionId").ValueKind.ShouldBe(JsonValueKind.Null);
        change.GetProperty("agentName").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task ListActivity_TokenOnHttp_CountsAsAgent()
    {
        var (_, token) = await Connect("Laptop", "users.manage");
        using var agent = AgentClient(token);
        await Register(agent, "bob");

        (await ActionsBy("agent")).ShouldBe(["register_user"]);
        (await ActionsBy("person")).ShouldBe(["create_agent_connection"]);
    }

    [Fact]
    public async Task Execute_WithToken_TagsAgentId()
    {
        var (id, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);

        var q = await Post(agent, "/api/queries/list_users", new { });

        q.ShouldSucceed();
        var span = Factory.Activities.ForTrace(q.TraceId).Where(a => a.DisplayName == "action list_users query").ToList().ShouldHaveSingleItem();
        span.GetTagItem("agent.id").ShouldBe(id.ToString());
        span.GetTagItem("user.id").ShouldBe(Factory.AdminId.ToString());
    }

    private static async Task<Guid> Register(HttpClient client, string name)
    {
        var e = await Change(client, "register_user", NewUser(name));
        e.ShouldSucceed();
        return ResultOf(e).GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> FirstChange(Guid user)
    {
        var q = await Query("get_history", new { aggregateType = "User", aggregateId = user.ToString() });
        q.ShouldSucceed();
        return q.Body[0];
    }

    private async Task<List<string?>> ActionsBy(string madeBy)
    {
        var q = await Query("list_activity", new { madeBy = new[] { madeBy } });
        q.ShouldSucceed();
        return [.. q.Body.EnumerateArray().Select(e => e.GetProperty("change").GetProperty("action").GetString())];
    }
}
