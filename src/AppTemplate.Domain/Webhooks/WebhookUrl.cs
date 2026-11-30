using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Webhooks;

/// <summary>
/// Where a webhook is sent: an absolute <c>https</c> URL, or <c>http</c> for a loopback host only. <see cref="Value"/>
/// is the parsed, escaped form, so the host checked against the allowlist is the host the request goes to.
/// </summary>
public sealed record WebhookUrl : IValueObject<WebhookUrl, string>
{
    public const int MaxLength = 2000;

    private WebhookUrl(string value) => Value = value;

    public string Value { get; }

    /// <summary>The host in its ASCII (IDN) form, lowercase, without port.</summary>
    public string Host => new Uri(Value).IdnHost;

    public static OneOf<WebhookUrl, ValidationError> Create(string? raw)
    {
        var trimmed = raw?.Trim() ?? string.Empty;
        if (trimmed.Length > MaxLength)
        {
            return TooLong(trimmed.Length);
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || !IsPlainHttpUrl(uri))
        {
            return new ValidationError(
                "webhook_url.invalid",
                "The webhook URL must be an absolute http(s) URL without user info, fragment or a trailing dot in the host.",
                "Provide a URL like https://hooks.example.com/path.");
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback)
        {
            return new ValidationError(
                "webhook_url.insecure",
                "The webhook URL uses http; only loopback hosts may.",
                "Use https, or http with localhost or 127.0.0.1 for local testing.");
        }

        return uri.AbsoluteUri.Length > MaxLength ? TooLong(uri.AbsoluteUri.Length) : new WebhookUrl(uri.AbsoluteUri);
    }

    public static WebhookUrl FromTrusted(string value) => new(value);

    private static bool IsPlainHttpUrl(Uri uri)
        => (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            && uri.UserInfo.Length == 0
            && uri.Fragment.Length == 0
            && AsciiHost(uri) is { Length: > 0 } host
            && !host.EndsWith('.');

    /// <summary>Null for a host that parses but has no ASCII form: <see cref="Uri"/> offers no way to ask without throwing.</summary>
    private static string? AsciiHost(Uri uri)
    {
        try
        {
            return uri.IdnHost;
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    private static ValidationError TooLong(int length)
        => new(
            "webhook_url.too_long",
            $"The webhook URL is {length} characters when escaped; the maximum is {MaxLength}.",
            $"Shorten the URL to at most {MaxLength} characters.");
}
