using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Webhooks;

public readonly record struct WebhookSubscriptionId : IValueObject<WebhookSubscriptionId, Guid>
{
    private WebhookSubscriptionId(Guid value) => Value = value;

    public Guid Value { get; }

    public static WebhookSubscriptionId From(Guid value) => new(value);

    public static WebhookSubscriptionId FromTrusted(Guid value) => new(value);
}
