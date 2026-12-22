using System.Net;
using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Http;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

/// <summary>Headers for callers without a browser, and no setup at all for an agent on <c>/mcp</c>.</summary>
public sealed class DevHeaderTests : DevTestBase
{
    [Fact]
    public async Task Mcp_NoHeaders_RunsAsDevAgent()
    {
        await using var agent = await ConnectMcpAsync();

        var tools = await agent.ListToolsAsync(cancellationToken: Ct);
        var users = await ListUsers(agent);

        tools.ShouldContain(t => t.Name == "grant_role");
        var user = users.ShouldHaveSingleItem();
        user.GetProperty("name").GetString().ShouldBe("dev-agent");
        Strings(user, "roles").ShouldBe(["admin"]);
    }

    [Fact]
    public async Task Api_NoHeaders_Returns401()
    {
        (await Query("list_users", new { })).ShouldFailWith("auth.required", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Api_NewUser_IsAdmin()
    {
        Send("X-Dev-User", "alice");

        var users = await Query("list_users", new { });

        users.ShouldSucceed();
        users.Body.GetProperty("items").EnumerateArray().Select(u => u.GetProperty("name").GetString()).ShouldBe(["alice", "dev-agent"], ignoreOrder: true);
        Strings(await SessionUser(Client), "roles").ShouldBe(["admin"]);
    }

    [Fact]
    public async Task Api_RolesHeader_SetsExactlyThoseRoles()
    {
        Send("X-Dev-User", "alice");
        Send("X-Dev-Roles", "Member,VIEWER");

        var refused = await Query("list_users", new { });

        refused.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        Strings(refused.Body.GetProperty("details"), "roles").ShouldBe(["member", "viewer"], ignoreOrder: true);
    }

    [Fact]
    public async Task Api_LaterWithoutRolesHeader_RolesUnchanged()
    {
        Send("X-Dev-User", "alice");
        Send("X-Dev-Roles", "viewer");
        Strings(await SessionUser(Client), "roles").ShouldBe(["viewer"]);

        Client.DefaultRequestHeaders.Remove("X-Dev-Roles");

        Strings(await SessionUser(Client), "roles").ShouldBe(["viewer"]);
    }

    [Fact]
    public async Task Api_EmptyRolesHeader_HasNoRoles()
    {
        Send("X-Dev-User", "alice");
        Send("X-Dev-Roles", "");

        Strings(await SessionUser(Client), "roles").ShouldBeEmpty();
    }

    [Fact]
    public async Task Mcp_ReadScope_ListsOnlyQueriesAsDevAgent()
    {
        Send("X-Dev-Scope", "app.read");
        await using var agent = await ConnectMcpAsync();

        var tools = await agent.ListToolsAsync(cancellationToken: Ct);

        tools.ShouldNotBeEmpty();
        tools.ShouldAllBe(t => t.ProtocolTool.Annotations!.ReadOnlyHint == true);
        (await ListUsers(agent)).ShouldHaveSingleItem().GetProperty("name").GetString().ShouldBe("dev-agent");
    }

    [Theory]
    [InlineData("/api/queries/list_users", "X-Dev-Roles", "X-Dev-User=alice", "X-Dev-Roles=Viewer,Owner")]
    [InlineData("/api/queries/list_users", "X-Dev-Roles", "X-Dev-User=alice", "X-Dev-Roles=0")]
    [InlineData("/api/queries/list_users", "X-Dev-Scope", "X-Dev-User=alice", "X-Dev-Scope=app.read app.delete")]
    [InlineData("/api/queries/list_users", "X-Dev-User", "X-Dev-User=dev-agent")]
    [InlineData("/api/queries/list_users", "X-Dev-User", "X-Dev-User=")]
    [InlineData("/api/queries/list_users", "X-Dev-User", "X-Dev-User=alice", "X-Dev-User=bob")]
    [InlineData("/api/queries/list_users", "X-Dev-Roles", "X-Dev-Roles=Admin")]
    [InlineData("/api/queries/list_users", "X-Dev-Scope", "X-Dev-Scope=app.read")]
    [InlineData("/api/queries/list_users", "X-Dev-Role", "X-Dev-User=alice", "X-Dev-Role=Viewer")]
    [InlineData("/mcp", "X-Dev-Roles", "X-Dev-Roles=Viewer")]
    [InlineData("/mcp", "X-Dev-Scope", "X-Dev-Scope=app.delete")]
    [InlineData("/mcp", "X-Dev-User", "X-Dev-User=")]
    public async Task Request_WrongHeader_ReturnsMalformedNamingIt(string path, string named, params string[] headers)
    {
        foreach (var header in headers)
        {
            var parts = header.Split('=', 2);
            Send(parts[0], parts[1]);
        }

        var response = await OriginCheckTests.PostWithOrigin(Client, path, origin: null);

        response.ShouldFailWith("request.malformed", HttpStatusCode.BadRequest);
        response.Body.GetProperty("details").GetProperty("path").GetString().ShouldBe(named);
        (await CountUsers()).ShouldBe(0);
    }

    /// <summary>Anyone may ask who is signed in, but "nobody" would hide the mistake in the header.</summary>
    [Fact]
    public async Task Session_WrongHeader_ReturnsMalformedNamingIt()
    {
        Send("X-Dev-User", "alice");
        Send("X-Dev-Roles", "Owner");

        using var message = await Client.GetAsync("/api/auth/session", Ct);
        var response = await ApiResponse.From(message);

        response.ShouldFailWith("request.malformed", HttpStatusCode.BadRequest);
        response.Body.GetProperty("details").GetProperty("path").GetString().ShouldBe("X-Dev-Roles");
        (await CountUsers()).ShouldBe(0);
    }

    /// <summary>A web page in the developer's browser can reach this port, so it must be stopped before the automatic sign-in.</summary>
    [Fact]
    public async Task Mcp_EvilOrigin_IsRefusedBeforeSignIn()
    {
        var response = await OriginCheckTests.PostWithOrigin(Client, "/mcp", "http://evil.example");

        response.ShouldFailWith("request.forbidden_origin", HttpStatusCode.Forbidden);
        (await CountUsers()).ShouldBe(0);
    }

    [Fact]
    public async Task Request_CookieAndHeader_HeaderWins()
    {
        var browser = NewBrowser();
        using var signedIn = await SubmitForm(browser, "bob", ["Viewer"]);
        (await SessionUser(browser)).GetProperty("name").GetString().ShouldBe("bob");

        browser.DefaultRequestHeaders.Add("X-Dev-User", "alice");

        (await SessionUser(browser)).GetProperty("name").GetString().ShouldBe("alice");
    }

    [Fact]
    public async Task DevAgent_AdminRemoved_IsRepairedOnNextCall()
    {
        await using var agent = await ConnectMcpAsync();
        var id = (await ListUsers(agent)).ShouldHaveSingleItem().GetProperty("id").GetGuid();
        Factory.SetRoles(id);

        var user = (await ListUsers(agent)).ShouldHaveSingleItem();

        Strings(user, "roles").ShouldBe(["admin"]);
    }

    /// <summary>An empty value is sent as a space: the test server drops a header without any value, and Kestrel does not.</summary>
    private void Send(string header, string value) => Client.DefaultRequestHeaders.Add(header, value.Length == 0 ? " " : value);

    private static async Task<List<JsonElement>> ListUsers(McpClient agent)
    {
        var result = await agent.CallToolAsync("list_users", new Dictionary<string, object?>(), cancellationToken: Ct);
        result.IsError.ShouldNotBe(true);
        return [.. result.StructuredContent.ShouldNotBeNull().GetProperty("items").EnumerateArray()];
    }

    private async Task<int> CountUsers()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(Ct);
    }
}
