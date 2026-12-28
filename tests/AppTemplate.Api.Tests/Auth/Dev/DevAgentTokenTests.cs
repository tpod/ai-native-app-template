using System.Net;
using System.Net.Http.Headers;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Http;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth.Dev;

/// <summary>In Development an agent without setup is the administrator <c>dev-agent</c>. One with a token never is.</summary>
public sealed class DevAgentTokenTests : DevTestBase
{
    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Settings["Agents:SigningKey"] = "agent-test-key-0123456789abcdef-0123";
        return factory;
    }

    [Theory]
    [InlineData("Bearer agt_wrong")]
    [InlineData("Bearer Bearer agt_wrong")]
    [InlineData("Bearer agt_one", "Bearer agt_two")]
    [InlineData("agt_wrong")]
    public async Task Mcp_WrongToken_IsNotDevAgent(params string[] headers)
    {
        Client.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", headers).ShouldBeTrue();

        var response = await OriginCheckTests.PostWithOrigin(Client, "/mcp", origin: null);

        response.ShouldFailWith("auth.token_invalid", HttpStatusCode.Unauthorized);
        (await CountUsers()).ShouldBe(0);
    }

    [Fact]
    public async Task Mcp_ValidToken_RunsAsOwner()
    {
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ConnectAs("alice"));
        await using var agent = await ConnectMcpAsync();

        var result = await agent.CallToolAsync("list_users", new Dictionary<string, object?>(), cancellationToken: Ct);

        result.IsError.ShouldNotBe(true);

        // dev-agent would have every tool.
        (await agent.ListToolsAsync(cancellationToken: Ct)).Select(t => t.Name).ShouldBe(["list_users"]);
    }

    [Fact]
    public async Task Mcp_TokenAndDevHeader_IsRefused()
    {
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await ConnectAs("alice"));
        Client.DefaultRequestHeaders.Add("X-Dev-User", "bob");

        var response = await OriginCheckTests.PostWithOrigin(Client, "/mcp", origin: null);

        response.ShouldFailWith("request.malformed", HttpStatusCode.BadRequest);
        response.Body.GetProperty("details").GetProperty("path").GetString().ShouldBe("Authorization");
    }

    /// <summary>A proxy in front of the app may ask for a password of its own.</summary>
    [Fact]
    public async Task Api_CookieAndBasicHeader_UsesCookie()
    {
        using var browser = NewBrowser();
        using var signedIn = await SubmitForm(browser, "bob", ["Admin"]);
        browser.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", "YTpi");

        var response = await OriginCheckTests.PostWithOrigin(browser, "/api/queries/list_users", origin: null);

        response.ShouldSucceed();
    }

    /// <summary>Connects an agent for this new administrator and signs out again. Returns its token.</summary>
    private async Task<string> ConnectAs(string user)
    {
        Client.DefaultRequestHeaders.Add("X-Dev-User", user);
        var lastDay = DateOnly.FromDateTime(Factory.Time.GetUtcNow().UtcDateTime).AddDays(1);
        var (_, e) = await PreviewAndExecute("create_agent_connection", new { name = "Laptop", permissions = new[] { "users.read" }, lastDay });
        e.ShouldSucceed();
        Client.DefaultRequestHeaders.Remove("X-Dev-User");
        return e.Body.GetProperty("result").GetProperty("token").GetString()!;
    }

    private async Task<int> CountUsers()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(Ct);
    }
}
