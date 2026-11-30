using System.Text.Json;
using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Outbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Webhooks;

/// <summary>Webhooks enabled for <c>good.example</c>, with the Notes fixture as the source of events.</summary>
public abstract class WebhookTestBase : OutboxTestBase
{
    protected const string AllowedHost = "good.example";
    protected const string SigningKey = "webhook-test-key-0123456789abcdef-0123";
    protected const string DefaultUrl = "https://good.example/hook";

    /// <summary>The live options: change <c>AllowedHosts</c> to act as an operator editing configuration.</summary>
    protected WebhookOptions WebhookOptions => Factory.Services.GetRequiredService<IOptions<WebhookOptions>>().Value;

    protected override ApiFactory CreateFactory() => new()
    {
        Settings =
        {
            ["Webhooks:AllowedHosts:0"] = AllowedHost,
            ["Webhooks:SigningKey"] = SigningKey,
        },
    };

    protected static JsonElement ResultOf(ApiResponse execute) => execute.Body.GetProperty("result");

    protected static string? StaleReasonOf(ApiResponse execute) => execute.Body.GetProperty("details").GetProperty("reason").GetString();

    /// <param name="events">The event filter; none means every event.</param>
    protected async Task<(Guid Id, string Secret)> CreateWebhook(string url = DefaultUrl, params string[] events)
    {
        var (_, e) = await PreviewAndExecute("create_webhook_subscription", Input(url, events));
        e.ShouldSucceed();
        return (ResultOf(e).GetProperty("id").GetGuid(), ResultOf(e).GetProperty("secret").GetString()!);
    }

    protected async Task DeleteWebhook(Guid id)
        => (await PreviewAndExecute("delete_webhook_subscription", new { subscriptionId = id })).execute.ShouldSucceed();

    protected static object Input(string url = DefaultUrl, params string[] events)
        => new { url, events = events.Length == 0 ? ["*"] : events };
}
