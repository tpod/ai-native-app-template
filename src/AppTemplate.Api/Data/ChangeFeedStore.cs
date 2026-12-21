using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Data;

/// <summary>What the change feed needs of one history row. The event and its payload stay behind.</summary>
public sealed record ChangeRow(
    long Id,
    string AggregateType,
    string AggregateId,
    int AggregateVersion,
    string? AccessGroups,
    string? PreviousAccessGroups,
    DateTimeOffset OccurredAt);

/// <summary>Reads committed changes from history for the live updates. It only reads.</summary>
public sealed class ChangeFeedStore(AppDbContext db)
{
    /// <summary>Rows with a larger id, oldest first.</summary>
    /// <param name="limit">Null reads them all.</param>
    public async Task<IReadOnlyList<ChangeRow>> ReadAfterAsync(long afterId, int? limit, CancellationToken ct)
    {
        IQueryable<HistoryEntry> rows = db.History.AsNoTracking().Where(h => h.Id > afterId).OrderBy(h => h.Id);
        if (limit is { } max)
        {
            rows = rows.Take(max);
        }

        return await rows
            .Select(h => new ChangeRow(
                h.Id, h.AggregateType, h.AggregateId, h.AggregateVersion, h.AccessGroups, h.PreviousAccessGroups, h.OccurredAt))
            .ToListAsync(ct);
    }

    /// <summary>The largest ids, smallest first.</summary>
    public async Task<IReadOnlyList<long>> ReadLatestIdsAsync(int count, CancellationToken ct)
    {
        var ids = await db.History.AsNoTracking().OrderByDescending(h => h.Id).Select(h => h.Id).Take(count).ToListAsync(ct);
        ids.Reverse();
        return ids;
    }
}
