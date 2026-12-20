using AppTemplate.Api.Data;

namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>
/// Remembers which history rows were seen. Postgres hands out ids before commit, so row 11 can become visible before
/// row 10. Reading only past the largest id would then lose row 10, so <see cref="SafeId"/> trails behind.
/// </summary>
internal sealed class ChangeFeedCursor(TimeSpan lateCommitWindow)
{
    private readonly SortedDictionary<long, DateTimeOffset> _firstSeen = [];

    /// <summary>Every row at or below this id has been handed out, or was too late. Read from here.</summary>
    public long SafeId { get; private set; }

    /// <param name="latestIds">The newest rows, smallest id first. They count as seen; a gap between them may still fill.</param>
    public void Start(IReadOnlyList<long> latestIds, DateTimeOffset now)
    {
        SafeId = latestIds.Count == 0 ? 0 : latestIds[0] - 1;
        foreach (var id in latestIds)
        {
            _firstSeen[id] = now;
        }
    }

    /// <summary>The rows not seen before.</summary>
    public IReadOnlyList<ChangeRow> Accept(IReadOnlyList<ChangeRow> rows, DateTimeOffset now)
    {
        List<ChangeRow> fresh = [.. rows.Where(r => r.Id > SafeId && _firstSeen.TryAdd(r.Id, now))];

        // Stop at the first young row: a lower id may still appear just below it.
        var settled = _firstSeen.TakeWhile(seen => now - seen.Value >= lateCommitWindow).Select(seen => seen.Key).ToList();
        foreach (var id in settled)
        {
            _firstSeen.Remove(id);
            SafeId = id;
        }

        return fresh;
    }
}
