using AppTemplate.Domain.Common;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Webhooks;

/// <summary>
/// An HTTP endpoint that receives committed events. Has no created timestamp: a time taken again at execute would
/// make every create differ from its preview. The created event's history row holds the time.
/// </summary>
[ReadPermission("webhooks.read")]
public sealed class WebhookSubscription : AggregateRoot<WebhookSubscriptionId>
{
    // EF only.
    private WebhookSubscription()
    {
        Url = null!;
        Filter = null!;
    }

    private WebhookSubscription(WebhookSubscriptionId id, WebhookUrl url, EventFilter filter)
    {
        Id = id;
        Url = url;
        Filter = filter;
        Status = WebhookSubscriptionStatus.Active;
    }

    public WebhookUrl Url { get; private set; }

    public EventFilter Filter { get; private set; }

    public WebhookSubscriptionStatus Status { get; private set; }

    /// <param name="allowedHosts">The exact host names webhooks may be sent to; empty means webhooks are off.</param>
    public static OneOf<WebhookSubscription, WebhooksDisabled, WebhookHostNotAllowed> Create(
        WebhookSubscriptionId id, WebhookUrl url, EventFilter filter, IReadOnlyCollection<string> allowedHosts)
    {
        if (allowedHosts.Count == 0)
        {
            return new WebhooksDisabled();
        }

        if (!allowedHosts.Contains(url.Host, StringComparer.OrdinalIgnoreCase))
        {
            return new WebhookHostNotAllowed(url.Host);
        }

        var webhook = new WebhookSubscription(id, url, filter);
        webhook.Raise(new WebhookSubscriptionCreated(id.Value, url.Value, filter.Names));
        return webhook;
    }

    public OneOf<Success> Delete()
    {
        if (Status == WebhookSubscriptionStatus.Active)
        {
            Status = WebhookSubscriptionStatus.Deleted;
            Raise(new WebhookSubscriptionDeleted(Id.Value));
        }

        return new Success();
    }
}
