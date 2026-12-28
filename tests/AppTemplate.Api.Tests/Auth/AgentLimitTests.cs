using System.Net;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Features.Agents;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>An agent may do only what its user may <b>and</b> its connection allows, checked on every call.</summary>
public sealed class AgentLimitTests : AgentTestBase
{
    private const string ListUsers = "/api/queries/list_users";
    private const string RegisterPreview = "/api/actions/register_user/preview";

    [Fact]
    public async Task Administrator_OnePermission_AgentCanDoOnlyThat()
    {
        var (_, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);

        (await Post(agent, ListUsers, new { })).ShouldSucceed();
        var refused = await Post(agent, RegisterPreview, NewUser("bob"));
        await using var mcp = await ConnectMcpAsync(agent);
        var tools = await mcp.ListToolsAsync(cancellationToken: Ct);

        refused.ShouldFailWith("auth.agent_limited", HttpStatusCode.Forbidden);
        refused.Body.GetProperty("details").GetProperty("permission").GetString().ShouldBe("users.manage");
        tools.Select(t => t.Name).ShouldBe(["list_users"]);
    }

    [Fact]
    public async Task Owner_LosesRole_AgentIsForbiddenOnNextCall()
    {
        var owner = Factory.CreateUser("ada", Role.Admin);
        SignInAs(owner);
        var (_, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);
        (await Post(agent, ListUsers, new { })).ShouldSucceed();

        Factory.SetRoles(owner, Role.Viewer);

        (await Post(agent, ListUsers, new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Owner_GainsRole_AgentGainsNothing()
    {
        var owner = Factory.CreateUser("vera", Role.Viewer);
        SignInAs(owner);
        var (_, token) = await Connect("Laptop", "settings.read");
        using var agent = AgentClient(token);

        Factory.SetRoles(owner, Role.Admin);

        (await Post(agent, ListUsers, new { })).ShouldFailWith("auth.agent_limited", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Execute_LimitNarrowedAfterPreview_IsRefused()
    {
        var (id, token) = await Connect("Laptop", "users.manage", "users.read");
        using var agent = AgentClient(token);
        var preview = await Post(agent, RegisterPreview, NewUser("bob"));
        preview.ShouldSucceed();

        (await PreviewAndExecute("update_agent_connection", new { connectionId = id, name = "Laptop", permissions = new[] { "users.read" } }))
            .execute.ShouldSucceed();
        var e = await Post(agent, "/api/actions/register_user", new Dictionary<string, object?>(NewUser("bob")) { ["previewToken"] = TokenOf(preview) });

        e.ShouldFailWith("auth.agent_limited", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Execute_DisconnectedAfterPreview_Returns401()
    {
        var (id, token) = await Connect("Laptop", "users.manage");
        using var agent = AgentClient(token);
        var preview = await Post(agent, RegisterPreview, NewUser("bob"));
        preview.ShouldSucceed();

        await Disconnect(id);
        var e = await Post(agent, "/api/actions/register_user", new Dictionary<string, object?>(NewUser("bob")) { ["previewToken"] = TokenOf(preview) });

        e.ShouldFailWith("auth.token_invalid", HttpStatusCode.Unauthorized);
        (await WithDb(db => db.Users.CountAsync(Ct))).ShouldBe(1);
    }

    [Theory]
    [InlineData("/api/actions/create_agent_connection/preview")]
    [InlineData("/api/actions/create_agent_connection")]
    [InlineData("/api/actions/update_agent_connection/preview")]
    [InlineData("/api/actions/disconnect_agent_connection/preview")]
    [InlineData("/api/queries/list_agent_connections")]
    [InlineData("/api/queries/list_all_agent_connections")]
    [InlineData("/api/queries/list_agent_permissions")]
    public async Task PeopleOnly_TokenOnHttp_IsRefused(string path)
    {
        var (_, token) = await Connect("Laptop", "users.read", "users.manage");
        using var agent = AgentClient(token);

        (await Post(agent, path, Input())).ShouldFailWith("auth.people_only", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task History_TypeOutsideLimit_IsHidden()
    {
        await PreviewAndExecute("register_user", NewUser("bob"));
        var (_, token) = await Connect("Laptop", "history.read");
        using var agent = AgentClient(token);

        var history = await Post(agent, "/api/queries/get_history", new { aggregateType = "User", aggregateId = Factory.AdminId });
        var activity = await Post(agent, "/api/queries/list_activity", new { });

        history.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        history.Body.GetProperty("suggestion").GetString().ShouldBe("Ask the user to allow 'users.read' for this agent on the My agents page.");
        activity.ShouldSucceed();
        activity.Body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public void Can_NoPermissionDeclared_IsFalseForAdministratorsAgent()
    {
        var admin = new CurrentUser(UserId.From(Guid.NewGuid()), new HashSet<Role> { Role.Admin }, AppScopes.All);
        var agent = admin with { Agent = new AgentLimit(AgentConnectionId.From(Guid.NewGuid()), new HashSet<string> { "users.read" }) };

        admin.Can(null).ShouldBeTrue();
        agent.Can(null).ShouldBeFalse();
        agent.Can("users.read").ShouldBeTrue();
        agent.Can("users.manage").ShouldBeFalse();
    }

    [Fact]
    public async Task Use_WithinFiveMinutes_StoresTimeOnce()
    {
        var (_, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);
        var start = Factory.Time.GetUtcNow();

        await Post(agent, ListUsers, new { });
        Factory.Time.Advance(TimeSpan.FromMinutes(4));
        await Post(agent, ListUsers, new { });
        (await LastUsed()).ShouldBe(start);

        Factory.Time.Advance(TimeSpan.FromMinutes(1));
        await Post(agent, ListUsers, new { });
        (await LastUsed()).ShouldBe(start.AddMinutes(5));
    }

    [Fact]
    public async Task Use_BetweenPreviewAndExecute_IsNotStale()
    {
        var (id, token) = await Connect("Laptop", "users.read");
        var input = new { connectionId = id, name = "Desktop", permissions = new[] { "users.read" } };
        var preview = await Preview("update_agent_connection", input);
        using var agent = AgentClient(token);
        (await Post(agent, ListUsers, new { })).ShouldSucceed();

        (await Execute("update_agent_connection", input, TokenOf(preview))).ShouldSucceed();

        (await LastUsed()).ShouldBe(Factory.Time.GetUtcNow());
    }

    private async Task<DateTimeOffset> LastUsed() => (await ListOwn()).ShouldHaveSingleItem().GetProperty("lastUsedAt").GetDateTimeOffset();
}
