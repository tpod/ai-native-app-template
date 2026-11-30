using AppTemplate.Api.Data;
using AppTemplate.Domain.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Webhooks;

/// <summary>Finds the webhooks events fan out to, and maps a webhook to and from its outbox subscriber key.</summary>
public sealed class WebhookFanOut(IOptions<WebhookOptions> options)
{
    public const string KeyPrefix = "webhook:";

    public static string KeyOf(WebhookSubscriptionId id) => $"{KeyPrefix}{id.Value:D}";

    public static bool TryParse(string subscriber, out WebhookSubscriptionId id)
    {
        id = default;
        if (!subscriber.StartsWith(KeyPrefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(subscriber.AsSpan(KeyPrefix.Length), "D", out var value))
        {
            return false;
        }

        id = WebhookSubscriptionId.From(value);
        return true;
    }

    /// <summary>The active webhooks in id order; empty, without a query, while no host is allowed.</summary>
    public async Task<IReadOnlyList<WebhookTarget>> LoadAsync(AppDbContext db, CancellationToken ct)
    {
        if (options.Value.AllowedHosts.Count == 0)
        {
            return [];
        }

        var webhooks = await db.WebhookSubscriptions.AsNoTracking()
            .Where(w => w.Status == WebhookSubscriptionStatus.Active)
            .OrderBy(w => w.Id)
            .ToListAsync(ct);
        return [.. webhooks.Select(w => new WebhookTarget(KeyOf(w.Id), w.Filter))];
    }
}
