using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Webhooks;

[Error("webhook.disabled", ErrorKind.Precondition, "Webhooks are disabled")]
public sealed record WebhooksDisabled : AppError
{
    public override string Message => "Webhooks are disabled: no host is allowed to receive them.";
    public override string Suggestion => "Ask the operator to list the receiver's host in Webhooks:AllowedHosts.";
}

[Error("webhook.host_not_allowed", ErrorKind.Forbidden, "Webhook host not allowed")]
public sealed record WebhookHostNotAllowed(string Host) : AppError
{
    public override string Message => $"Host '{Host}' is not allowed to receive webhooks.";
    public override string Suggestion => "Use a URL on an allowed host, or ask the operator to add this host to Webhooks:AllowedHosts.";
    public override object? Details => new { host = Host };
}

[Error("webhook.not_found", ErrorKind.NotFound, "Webhook subscription not found")]
public sealed record WebhookNotFound(WebhookSubscriptionId SubscriptionId) : AppError
{
    public override string Message => $"Webhook subscription {SubscriptionId.Value} does not exist.";
    public override string Suggestion => "Check the id; list_webhook_subscriptions returns the active subscription ids.";
    public override object? Details => new { subscriptionId = SubscriptionId.Value };
}
