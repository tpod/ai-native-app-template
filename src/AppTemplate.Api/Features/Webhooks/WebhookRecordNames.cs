using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Webhooks;

/// <summary>The host only: the path and query of a webhook's URL can hold the receiver's credentials.</summary>
public sealed class WebhookRecordNames : IRecordNames
{
    public string AggregateType => nameof(WebhookSubscription);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<WebhookSubscriptionId> wanted = [.. ids.Select(WebhookSubscriptionId.From)];
        return await db.WebhookSubscriptions.AsNoTracking()
            .Where(w => wanted.Contains(w.Id))
            .ToDictionaryAsync(w => w.Id.Value, w => new Uri(w.Url.Value).Host, ct);
    }
}
