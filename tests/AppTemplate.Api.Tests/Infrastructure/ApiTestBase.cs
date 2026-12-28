using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Actions.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace AppTemplate.Api.Tests.Infrastructure;

public abstract class ApiTestBase : IAsyncLifetime
{
    protected ApiFactory Factory { get; private set; } = null!;
    protected HttpClient Client { get; private set; } = null!;

    /// <summary>Override to pass constructor arguments (for example fixture flags) to the factory.</summary>
    protected virtual ApiFactory CreateFactory() => new();

    /// <summary>Override to register or replace services; runs before the host builds.</summary>
    protected virtual void ConfigureServices(IServiceCollection services)
    {
    }

    /// <summary>Override to set up what every test of a class needs. Call the base first.</summary>
    public virtual ValueTask InitializeAsync()
    {
        Factory = CreateFactory();
        Factory.ConfigureTestServices += ConfigureServices;
        Client = Factory.CreateDefaultClient(new OutputDumpHandler(Factory.Activities));
        SignInAs(Factory.AdminId);
        return ValueTask.CompletedTask;
    }

    /// <summary>Makes every later request of <see cref="Client"/> come from this user. No scopes given means both. Tests start as an administrator.</summary>
    protected void SignInAs(Guid userId, params string[] scopes) => TestAuth.SignIn(Client, userId, scopes);

    /// <summary>Makes every later request of <see cref="Client"/> anonymous.</summary>
    protected void SignOut() => TestAuth.SignOut(Client);

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>POST /api/actions/{action}/preview with the input as the body.</summary>
    protected Task<ApiResponse> Preview(string action, object input) => Post($"/api/actions/{action}/preview", ToObject(input));

    /// <summary>POST /api/actions/{action} with the input fields plus <c>previewToken</c>.</summary>
    protected Task<ApiResponse> Execute(string action, object input, string token)
    {
        var body = ToObject(input);
        body["previewToken"] = token;
        return Post($"/api/actions/{action}", body);
    }

    /// <summary>POST /api/actions/{action} with the input fields, <c>previewToken</c> and an optional <c>reason</c>.</summary>
    protected Task<ApiResponse> Execute(string action, object input, string token, string? reason)
    {
        var body = ToObject(input);
        body["previewToken"] = token;
        body["reason"] = reason;
        return Post($"/api/actions/{action}", body);
    }

    /// <summary>Previews, then executes with the returned token. Execute is skipped (and returns the preview) when the preview fails.</summary>
    protected async Task<(ApiResponse preview, ApiResponse execute)> PreviewAndExecute(string action, object input)
    {
        var preview = await Preview(action, input);
        if ((int)preview.Status is < 200 or > 299)
        {
            return (preview, preview);
        }

        return (preview, await Execute(action, input, TokenOf(preview)));
    }

    /// <summary>
    /// <see cref="PreviewAndExecute"/> with the clock moved in between, as it does for a real caller. An action that
    /// writes or plans a moment needs it: with a clock that stands still, a preview that follows the clock never differs.
    /// </summary>
    protected async Task<(ApiResponse preview, ApiResponse execute)> PreviewAndExecuteLater(string action, object input, TimeSpan? later = null)
    {
        var preview = await Preview(action, input);
        if ((int)preview.Status is < 200 or > 299)
        {
            return (preview, preview);
        }

        Factory.Time.Advance(later ?? TimeSpan.FromSeconds(1));
        return (preview, await Execute(action, input, TokenOf(preview)));
    }

    /// <summary>POST /api/queries/{action} with the input as the body.</summary>
    protected Task<ApiResponse> Query(string action, object input) => Post($"/api/queries/{action}", ToObject(input));

    /// <summary>An MCP client on <see cref="Client"/>, so it is signed in as the same user.</summary>
    protected Task<McpClient> ConnectMcpAsync()
        => McpClient.CreateAsync(
            new HttpClientTransport(
                new HttpClientTransportOptions { Endpoint = new Uri(Client.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
                Client,
                loggerFactory: null,
                ownsHttpClient: false),
            cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>Delivers every claimable outbox row now. Returns the rows claimed. Advance <c>Factory.Time</c> for retries.</summary>
    protected Task<int> DrainOutboxAsync()
        => Factory.Services.GetRequiredService<OutboxProcessor>().DrainAsync(TestContext.Current.CancellationToken);

    /// <summary>Runs every planned run that is due now. Returns the runs started. Advance <c>Factory.Time</c> to a due date first.</summary>
    protected Task<int> RunScheduledAsync()
        => Factory.Services.GetRequiredService<SchedulerProcessor>().DrainAsync(TestContext.Current.CancellationToken);

    protected static string TokenOf(ApiResponse preview)
        => preview.Body.GetProperty("previewToken").GetString()
            ?? throw new InvalidOperationException($"No previewToken in {preview.Body}");

    /// <summary>The <c>id</c> of the first <c>added</c> change for <paramref name="entity"/>.</summary>
    protected static string IdFromChanges(ApiResponse preview, string entity = "Note")
        => preview.Body.GetProperty("changes").EnumerateArray()
            .Where(c => c.GetProperty("entity").GetString() == entity && c.GetProperty("op").GetString() == "added")
            .Select(c => c.GetProperty("id").GetString())
            .FirstOrDefault()
            ?? throw new InvalidOperationException($"No added {entity} change in {preview.Body}");

    private async Task<ApiResponse> Post(string path, JsonObject body)
    {
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return await ApiResponse.From(await Client.PostAsync(path, content, TestContext.Current.CancellationToken));
    }

    private static JsonObject ToObject(object input)
        => JsonSerializer.SerializeToNode(input, JsonSerializerOptions.Web) as JsonObject
            ?? throw new ArgumentException("Input must serialize to a JSON object.", nameof(input));

    /// <summary>After every request, writes the span dump and response body to the test output (shown when the test fails).</summary>
    private sealed class OutputDumpHandler(ActivityCapture activities) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            var traceId = response.Headers.TryGetValues("X-Trace-Id", out var v) ? v.FirstOrDefault() ?? "" : "";
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{request.Method} {request.RequestUri?.PathAndQuery} -> {(int)response.StatusCode}\n{activities.Dump(traceId)}{body}");
            return response;
        }
    }
}
