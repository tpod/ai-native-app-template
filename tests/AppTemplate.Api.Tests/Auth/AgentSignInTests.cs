using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Api.Tests.Features.Agents;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;
using Shouldly;

namespace AppTemplate.Api.Tests.Auth;

/// <summary>A token signs an agent in as its user, on MCP and the HTTP API. One that does not work is refused, never ignored.</summary>
public sealed class AgentSignInTests : AgentTestBase
{
    private const string ListUsers = "/api/queries/list_users";
    private static readonly string[] Paths = ["/mcp", ListUsers, "/api/actions/register_user/preview"];

    private readonly LogCapture _logs = new();

    protected override void ConfigureServices(IServiceCollection services) => services.AddSingleton<ILoggerProvider>(_logs);

    [Fact]
    public async Task Token_McpAndApi_RunAsOwner()
    {
        var (_, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);

        var http = await Post(agent, ListUsers, new { });
        await using var mcp = await ConnectMcpAsync(agent);
        var tool = await mcp.CallToolAsync("list_users", new Dictionary<string, object?>(), cancellationToken: Ct);

        http.ShouldSucceed();
        http.Headers.GetValues("X-User-Id").ShouldBe([Factory.AdminId.ToString()]);
        tool.IsError.ShouldNotBe(true);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("disconnected")]
    [InlineData("ended")]
    [InlineData("not_allowed")]
    public async Task Token_Unusable_Returns401WithReason(string reason)
    {
        var owner = Factory.CreateUser("ada", Role.Admin);
        SignInAs(owner);
        var (id, token) = await Connect("Laptop", "users.read", "users.manage");
        switch (reason)
        {
            case "unknown":
                token = token[..^1] + (token[^1] == 'A' ? 'B' : 'A');
                break;
            case "disconnected":
                await Disconnect(id);
                break;
            case "ended":
                SetClock("2026-04-01T00:00:00Z");
                break;
            default:
                Factory.SetRoles(owner);
                break;
        }

        using var agent = AgentClient(token);
        foreach (var path in Paths)
        {
            await ShouldRefuse(agent, path, reason);
        }
    }

    [Fact]
    public async Task Token_BadlyPasted_Returns401()
    {
        var (_, token) = await Connect("Laptop", "users.read");
        string[][] wrong =
        [
            [$"Bearer Bearer {token}"],
            [$"Bearer {token[..60]}"],
            [$"Bearer {token}", $"Bearer {token}"],
            ["Bearer"],
        ];

        foreach (var headers in wrong)
        {
            using var agent = Factory.CreateClient();
            agent.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", headers).ShouldBeTrue();
            foreach (var path in Paths)
            {
                await ShouldRefuse(agent, path, "unknown");
            }
        }
    }

    /// <summary>Without a key, any signature would be one that anybody can make.</summary>
    [Fact]
    public async Task Token_NoSigningKey_IsRefused()
    {
        var (_, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);
        Factory.Services.GetRequiredService<IOptions<AgentOptions>>().Value.SigningKey = "";

        await ShouldRefuse(agent, "/mcp", "unknown");
    }

    [Fact]
    public async Task Token_AcceptedOrRefused_IsNotLogged()
    {
        var (id, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);

        (await Post(agent, ListUsers, new { })).ShouldSucceed();
        await Disconnect(id);
        await ShouldRefuse(agent, ListUsers, "disconnected");

        _logs.Messages.ShouldContain(m => m.Contains("token was refused"));
        _logs.Messages.ShouldNotContain(m => m.Contains("agt_"));
    }

    [Fact]
    public async Task Mcp_BasicHeader_Returns401()
    {
        using var agent = Factory.CreateClient();
        agent.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", "YTpi");

        await ShouldRefuse(agent, "/mcp", "unknown");
    }

    /// <summary>Elsewhere a token means nothing: the session would hand out the key of the browser's store.</summary>
    [Fact]
    public async Task SessionAndChangeStream_WithToken_AreSignedOut()
    {
        var (_, token) = await Connect("Laptop", "users.read");
        using var agent = AgentClient(token);

        using var session = await agent.GetAsync("/api/auth/session", Ct);
        using var changes = await agent.GetAsync("/api/changes", HttpCompletionOption.ResponseHeadersRead, Ct);

        var body = (await ApiResponse.From(session)).Body;
        body.GetProperty("user").ValueKind.ShouldBe(JsonValueKind.Null);
        body.GetProperty("cacheKey").ValueKind.ShouldBe(JsonValueKind.Null);
        changes.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task ShouldRefuse(HttpClient agent, string path, string reason)
    {
        var r = await Post(agent, path, new { });

        r.ShouldFailWith("auth.token_invalid", HttpStatusCode.Unauthorized);
        r.Body.GetProperty("details").GetProperty("reason").GetString().ShouldBe(reason, path);
        r.Headers.WwwAuthenticate.ShouldHaveSingleItem().Scheme.ShouldBe("Bearer");
        r.Body.GetRawText().ShouldNotContain("agt_");
    }

    private sealed class LogCapture : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}

/// <summary>The last day ends at midnight where the app is, not in UTC.</summary>
public sealed class AgentLastDayZoneTests : AgentTestBase
{
    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Settings["Settings:TimeZone"] = "Europe/Stockholm";
        return factory;
    }

    [Fact]
    public async Task Token_LastDayInOtherZone_EndsAtLocalMidnight()
    {
        var (_, e) = await PreviewAndExecute("create_agent_connection", Input("Laptop", "2026-03-10", "users.read"));
        using var agent = AgentClient(ResultOf(e).GetProperty("token").GetString()!);

        SetClock("2026-03-10T22:59:00Z");
        (await Post(agent, "/api/queries/list_users", new { })).ShouldSucceed();

        SetClock("2026-03-10T23:00:00Z");
        (await Post(agent, "/api/queries/list_users", new { })).ShouldFailWith("auth.token_invalid", HttpStatusCode.Unauthorized);
    }
}
