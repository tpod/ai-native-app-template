using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace AppTemplate.Api.Tests.Features.Agents;

/// <summary>Agent connections with a signing key, and without fixtures. The clock starts on 1 January 2026.</summary>
public abstract class AgentTestBase : ApiTestBase
{
    protected const string SigningKey = "agent-test-key-0123456789abcdef-0123";
    protected const string LastDay = "2026-03-31";

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override ApiFactory CreateFactory()
    {
        var factory = new ApiFactory(includeFixtures: false);
        factory.Settings["Agents:SigningKey"] = SigningKey;
        return factory;
    }

    protected static object Input(string name = "Laptop", string lastDay = LastDay, params string[] permissions)
        => new { name, permissions = permissions.Length == 0 ? ["settings.read"] : permissions, lastDay };

    /// <summary>Connects an agent for the user that <c>Client</c> is signed in as, until <see cref="LastDay"/>.</summary>
    protected async Task<(Guid Id, string Token)> Connect(string name, params string[] permissions)
    {
        var (_, e) = await PreviewAndExecute("create_agent_connection", Input(name, LastDay, permissions));
        e.ShouldSucceed();
        return (ResultOf(e).GetProperty("id").GetGuid(), ResultOf(e).GetProperty("token").GetString()!);
    }

    protected async Task Disconnect(Guid id)
        => (await PreviewAndExecute("disconnect_agent_connection", new { connectionId = id })).execute.ShouldSucceed();

    protected static JsonElement ResultOf(ApiResponse execute) => execute.Body.GetProperty("result");

    protected static string? StaleReasonOf(ApiResponse execute) => execute.Body.GetProperty("details").GetProperty("reason").GetString();

    protected async Task<List<JsonElement>> ListOwn()
    {
        var q = await Query("list_agent_connections", new { });
        q.ShouldSucceed();
        return [.. q.Body.GetProperty("items").EnumerateArray()];
    }

    /// <summary>A client without any sign-in of the tests, so only the token says who calls.</summary>
    protected HttpClient AgentClient(string token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected static async Task<ApiResponse> Post(HttpClient client, string path, object body)
    {
        using var content = new StringContent(JsonSerializer.Serialize(body, JsonSerializerOptions.Web), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(path, content, Ct);
        return await ApiResponse.From(response);
    }

    /// <summary>Previews and executes a change over HTTP with the agent's token.</summary>
    protected static async Task<ApiResponse> Change(HttpClient agent, string action, Dictionary<string, object?> input)
    {
        var preview = await Post(agent, $"/api/actions/{action}/preview", input);
        preview.ShouldSucceed();
        return await Post(agent, $"/api/actions/{action}", new Dictionary<string, object?>(input) { ["previewToken"] = TokenOf(preview) });
    }

    protected static Dictionary<string, object?> NewUser(string name) => new() { ["name"] = name, ["issuer"] = "test", ["subject"] = name };

    protected static Task<McpClient> ConnectMcpAsync(HttpClient client)
        => McpClient.CreateAsync(
            new HttpClientTransport(
                new HttpClientTransportOptions { Endpoint = new Uri(client.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
                client,
                loggerFactory: null,
                ownsHttpClient: false),
            cancellationToken: Ct);

    protected void SetClock(string utc) => Factory.Time.SetUtcNow(DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture));

    protected async Task<T> WithDb<T>(Func<AppDbContext, Task<T>> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        await using var scope = Factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
