using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Domain.Webhooks;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Webhooks;

/// <summary>Posts one event to one webhook, signed per Standard Webhooks v1. Any answer outside 2xx fails the attempt.</summary>
public sealed class WebhookSender(
    IHttpClientFactory clients,
    WebhookSecrets secrets,
    TimeProvider time,
    IOptions<JsonOptions> jsonOptions)
{
    public const string ClientName = "webhooks";

    /// <exception cref="HttpRequestException">The receiver answered outside 2xx, or could not be reached.</exception>
    public async Task SendAsync(WebhookSubscriptionId id, WebhookUrl url, OutboxEnvelope envelope, CancellationToken ct)
    {
        // Serialized once: the signature must cover the exact bytes sent.
        var body = JsonSerializer.SerializeToUtf8Bytes(envelope, jsonOptions.Value.SerializerOptions);
        var deliveryId = envelope.Id.ToString(CultureInfo.InvariantCulture);
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds();

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url.Value));
        request.Content = new ByteArrayContent(body);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.Add("Webhook-Id", deliveryId);
        request.Headers.Add("Webhook-Timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
        request.Headers.Add("Webhook-Signature", WebhookSecrets.Sign(secrets.KeyFor(id), deliveryId, timestamp, body));

        using var client = clients.CreateClient(ClientName);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            // Stored on the row: the status only, never the URL or the receiver's answer.
            throw new HttpRequestException($"Webhook answered {(int)response.StatusCode}.", inner: null, response.StatusCode);
        }
    }
}
