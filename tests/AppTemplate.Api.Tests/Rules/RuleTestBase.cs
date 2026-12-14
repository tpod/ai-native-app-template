using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace AppTemplate.Api.Tests.Rules;

/// <summary>Helpers for the business rule tests, which use only the Note fixture's made-up rules.</summary>
public abstract class RuleTestBase : ApiTestBase
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected async Task<string> CreateNote(string text)
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text });
        e.ShouldSucceed();
        return IdFromChanges(p);
    }

    protected Task<McpClient> ConnectAsync()
        => McpClient.CreateAsync(
            new HttpClientTransport(
                new HttpClientTransportOptions { Endpoint = new Uri(Client.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
                Client,
                loggerFactory: null,
                ownsHttpClient: false),
            cancellationToken: Ct);

    /// <summary>The <c>details.rules</c> of a rule error.</summary>
    protected static List<JsonElement> RulesOf(JsonElement problem)
        => [.. problem.GetProperty("details").GetProperty("rules").EnumerateArray()];

    protected static JsonElement BodyOf(CallToolResult result)
        => result.StructuredContent ?? throw new InvalidOperationException("No structured content.");
}
