using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Webhooks;

public sealed record ListWebhookSubscriptionsInput;

public sealed record WebhookSubscriptionDto(Guid Id, string Url, IReadOnlyList<string> Events, DateTimeOffset CreatedAt);

[Query("list_webhook_subscriptions", "List active webhook subscriptions, oldest first. Signing secrets are never shown.", Permission = "webhooks.read")]
public sealed class ListWebhookSubscriptions : IQuery<ListWebhookSubscriptionsInput, IReadOnlyList<WebhookSubscriptionDto>>
{
    public async Task<OneOf<IReadOnlyList<WebhookSubscriptionDto>>> Run(ListWebhookSubscriptionsInput input, ActionContext ctx)
    {
        var webhooks = await ctx.Db.WebhookSubscriptions.AsNoTracking()
            .Where(w => w.Status == WebhookSubscriptionStatus.Active)
            .ToListAsync(ctx.CancellationToken);

        // The created time lives in history only. Joined here rather than in SQL, because formatting a guid as
        // history stores it differs per provider.
        var ids = webhooks.Select(w => w.Id.Value.ToString("D")).ToList();
        var created = EventNames.Of(typeof(WebhookSubscriptionCreated)).Name;
        var history = await ctx.Db.History.AsNoTracking()
            .Where(h => h.AggregateType == nameof(WebhookSubscription) && h.EventType == created && ids.Contains(h.AggregateId))
            .Select(h => new { h.Id, h.AggregateId, h.OccurredAt })
            .ToDictionaryAsync(h => h.AggregateId, ctx.CancellationToken);

        return webhooks
            .Select(w => (Webhook: w, Created: history[w.Id.Value.ToString("D")]))
            .OrderBy(x => x.Created.Id)
            .Select(x => new WebhookSubscriptionDto(x.Webhook.Id.Value, x.Webhook.Url.Value, x.Webhook.Filter.Names, x.Created.OccurredAt))
            .ToList();
    }
}
