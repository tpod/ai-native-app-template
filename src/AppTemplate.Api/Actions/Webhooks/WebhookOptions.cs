using System.Text;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Webhooks;

/// <summary>Webhook settings, bound to the <c>Webhooks</c> configuration section. Off until a host is allowed.</summary>
public sealed class WebhookOptions
{
    public const string Section = "Webhooks";
    public const int MinKeyBytes = 32;

    /// <summary>Exact host names webhooks may be sent to, on any port. Empty turns webhooks off.</summary>
    public List<string> AllowedHosts { get; } = [];

    /// <summary>Every subscription's secret is derived from this key; changing it changes every secret.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public bool Allows(string host) => AllowedHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
}

public sealed class WebhookOptionsValidator : IValidateOptions<WebhookOptions>
{
    public ValidateOptionsResult Validate(string? name, WebhookOptions options)
        => options.AllowedHosts.Count == 0 || Encoding.UTF8.GetByteCount(options.SigningKey ?? string.Empty) >= WebhookOptions.MinKeyBytes
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"{WebhookOptions.Section}:SigningKey must be at least {WebhookOptions.MinKeyBytes} UTF-8 bytes when {WebhookOptions.Section}:AllowedHosts is set.");
}
