using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Webhooks;

// Neither is an IWebhookEvent: their payloads hold other receivers' URLs, which often carry tokens.
[Event("webhook_subscription.created", 1)]
public sealed record WebhookSubscriptionCreated(Guid SubscriptionId, string Url, IReadOnlyList<string> Events) : IDomainEvent;

[Event("webhook_subscription.deleted", 1)]
public sealed record WebhookSubscriptionDeleted(Guid SubscriptionId) : IDomainEvent;
