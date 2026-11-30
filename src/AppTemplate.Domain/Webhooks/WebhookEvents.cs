using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Webhooks;

[Event("webhook_subscription.created", 1)]
public sealed record WebhookSubscriptionCreated(Guid SubscriptionId, string Url, IReadOnlyList<string> Events) : IDomainEvent;

[Event("webhook_subscription.deleted", 1)]
public sealed record WebhookSubscriptionDeleted(Guid SubscriptionId) : IDomainEvent;
