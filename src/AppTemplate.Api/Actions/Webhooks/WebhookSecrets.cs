using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AppTemplate.Domain.Webhooks;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Webhooks;

/// <summary>
/// Derives each subscription's signing secret from <c>Webhooks:SigningKey</c> and its id, so no secret is stored or
/// enters a change set. Secrets and signatures follow Standard Webhooks v1.
/// </summary>
public sealed class WebhookSecrets(IOptions<WebhookOptions> options)
{
    private const string SecretPrefix = "whsec_";

    /// <summary>The HMAC key: the bytes the secret's text encodes.</summary>
    public byte[] KeyFor(WebhookSubscriptionId id)
        => HMACSHA256.HashData(Encoding.UTF8.GetBytes(options.Value.SigningKey), Encoding.UTF8.GetBytes(id.Value.ToString("D")));

    /// <summary>The secret as the receiver stores it. Only the create action's result may carry it.</summary>
    public string SecretFor(WebhookSubscriptionId id) => SecretPrefix + Convert.ToBase64String(KeyFor(id));

    /// <summary>The <c>Webhook-Signature</c> value over <c>{id}.{timestamp}.{body}</c>.</summary>
    public static string Sign(byte[] key, string id, long timestamp, ReadOnlySpan<byte> body)
    {
        var prefix = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{id}.{timestamp}."));
        byte[] signed = [.. prefix, .. body];
        return "v1," + Convert.ToBase64String(HMACSHA256.HashData(key, signed));
    }
}
