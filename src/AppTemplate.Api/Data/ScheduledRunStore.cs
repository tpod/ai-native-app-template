using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Data;

/// <summary>
/// Claims and settles planned runs, the way <see cref="OutboxStore"/> does for deliveries (<c>StateChangeTests</c>
/// allows it by name). It changes bookkeeping only: what a run does and whether it is done, cancelled or needs attention
/// is changed by actions. Provider-specific SQL lives here and nowhere else.
/// </summary>
public sealed class ScheduledRunStore(AppDbContext db)
{
    /// <summary>Steps through the index from group to group. DISTINCT would read every run, at every poll.</summary>
    private const string GroupsSql = """
        WITH RECURSIVE g("Value") AS (
            SELECT MIN("Group") FROM "ScheduledRuns"
            UNION ALL
            SELECT (SELECT MIN(r."Group") FROM "ScheduledRuns" r WHERE r."Group" > g."Value") FROM g WHERE g."Value" IS NOT NULL)
        SELECT "Value" FROM g WHERE "Value" IS NOT NULL
        """;

    /// <summary>Whether a run of the group waits to start: a cheap look before anything is locked or counted.</summary>
    /// <remarks>Reads the earliest run. Asked whether any is due, Postgres may scan the table when many are.</remarks>
    public async Task<bool> AnyDueAsync(string group, DateTimeOffset now, CancellationToken ct)
        => await db.ScheduledRuns.Where(r => r.Group == group && r.State == RunState.Planned)
            .OrderBy(r => r.ReadyAt).Select(r => (DateTimeOffset?)r.ReadyAt).FirstOrDefaultAsync(ct) <= now;

    /// <summary>The groups with a run that waits to start, other than <paramref name="declared"/> and those that are stopped.</summary>
    public async Task<IReadOnlyList<string>> OtherDueGroupsAsync(IReadOnlyCollection<string> declared, DateTimeOffset now, CancellationToken ct)
    {
        List<string> due = [];
        var stopped = await db.ScheduleGroupStates.Where(s => s.Stopped).Select(s => s.Name).ToListAsync(ct);
        foreach (var group in (await db.Database.SqlQueryRaw<string>(GroupsSql).ToListAsync(ct)).Except([.. declared, .. stopped], StringComparer.Ordinal))
        {
            if (await AnyDueAsync(group, now, ct))
            {
                due.Add(group);
            }
        }

        return due;
    }

    /// <summary>
    /// <see cref="ClaimAsync(string, int, int, DateTimeOffset, DateTimeOffset, CancellationToken)"/> with as many new
    /// starts as the group has left in the last hour and, with a daily limit, the last 24 hours. On Postgres, claims of one
    /// group wait for each other, so the limit holds for all instances together.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ClaimWithinLimitAsync(
        string group, int perHour, int? perDay, int batchSize, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"schedule:" + group}))", ct);
        }

        // Read after the lock, so a stop that is committed holds for every instance.
        if (await db.ScheduleGroupStates.AnyAsync(s => s.Name == group && s.Stopped, ct))
        {
            return [];
        }

        var left = perHour - await StartedSinceAsync(group, now.AddHours(-1), ct);
        if (perDay is { } daily && left > 0)
        {
            left = Math.Min(left, daily - await StartedSinceAsync(group, now.AddDays(-1), ct));
        }

        var claimed = await ClaimAsync(group, Math.Max(left, 0), batchSize, now, leaseUntil, ct);
        await transaction.CommitAsync(ct);
        return claimed;
    }

    /// <summary>
    /// Takes due runs of a group for this worker until <paramref name="leaseUntil"/>, oldest first: runs that started
    /// before, then at most <paramref name="newStarts"/> others. A record has one run at a time, its earliest. On Postgres,
    /// rows another worker is claiming are skipped, not waited for.
    /// </summary>
    /// <remarks>Taking over an expired lease counts as a failure: the worker that had it crashed or hung.</remarks>
    public async Task<IReadOnlyList<Guid>> ClaimAsync(
        string group, int newStarts, int batchSize, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken ct)
    {
        var claimed = await ClaimAsync(started: true, group, batchSize, now, leaseUntil, ct);
        var room = Math.Min(newStarts, batchSize - claimed.Count);
        return room > 0 ? [.. claimed, .. await ClaimAsync(started: false, group, room, now, leaseUntil, ct)] : claimed;
    }

    /// <summary>
    /// The claimed runs with the history row that planned them, nearest date first, untracked. A run that a person moved
    /// just after the claim has no lease and is left out: its new attempt would otherwise pass for the claimed one.
    /// </summary>
    public async Task<IReadOnlyList<ScheduledRun>> LoadAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        => await db.ScheduledRuns.AsNoTracking().Include(r => r.PlannedBy)
            .Where(r => ids.Contains(r.Id) && r.LeaseUntil != null).OrderBy(r => r.DueAt).ThenBy(r => r.Id).ToListAsync(ct);

    // Each of these is guarded by the attempt it claimed: a worker whose lease expired, or whose run a person changed
    // meanwhile, cannot overwrite what is newer.

    /// <summary>
    /// Extends the lease just before the run starts. 0 means that it must not start: it is no longer this worker's, or its
    /// group was stopped since the claim.
    /// </summary>
    public Task<int> RenewLeaseAsync(Guid id, int attempt, DateTimeOffset leaseUntil, CancellationToken ct)
        => Claimed(id, attempt)
            .Where(r => !db.ScheduleGroupStates.Any(s => s.Name == r.Group && s.Stopped))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.LeaseUntil, leaseUntil), ct);

    /// <summary>Undoes the claim of a run that did not start, so that it waits again and counts towards the limit later. One that
    /// started before, and failed or waited, already counts and keeps its first start. 0 when it is not this worker's.</summary>
    public Task<int> GiveBackAsync(Guid id, int attempt, CancellationToken ct)
        => Claimed(id, attempt).ExecuteUpdateAsync(
            s => s.SetProperty(r => r.LeaseUntil, (DateTimeOffset?)null)
                .SetProperty(r => r.FirstStartedAt, r => r.Failures > 0 || r.LastErrorCode != null ? r.FirstStartedAt : null),
            ct);

    /// <summary>Lets the run try again at <paramref name="readyAt"/> and counts the failure.</summary>
    public Task<int> FailAsync(Guid id, int attempt, string errorCode, string error, DateTimeOffset readyAt, CancellationToken ct)
        => Claimed(id, attempt).ExecuteUpdateAsync(
            s => s.SetProperty(r => r.Failures, r => r.Failures + 1)
                .SetProperty(r => r.ReadyAt, readyAt)
                .SetProperty(r => r.LastErrorCode, errorCode)
                .SetProperty(r => r.LastError, Truncate(error))
                .SetProperty(r => r.LeaseUntil, (DateTimeOffset?)null),
            ct);

    /// <summary>Lets the run try again at <paramref name="readyAt"/>, when nothing went wrong and it only came too early.</summary>
    public Task<int> WaitAsync(Guid id, int attempt, string errorCode, string error, DateTimeOffset readyAt, CancellationToken ct)
        => Claimed(id, attempt).ExecuteUpdateAsync(
            s => s.SetProperty(r => r.ReadyAt, readyAt)
                .SetProperty(r => r.LastErrorCode, errorCode)
                .SetProperty(r => r.LastError, Truncate(error))
                .SetProperty(r => r.LeaseUntil, (DateTimeOffset?)null),
            ct);

    /// <summary>For each group, how many runs could start and have not, and how many need attention.</summary>
    public async Task<(Dictionary<string, long> Overdue, Dictionary<string, long> NeedsAttention)> CountWaitingAsync(DateTimeOffset now, CancellationToken ct)
    {
        var counts = await db.ScheduledRuns
            .Where(r => (r.State == RunState.Planned && r.ReadyAt <= now) || r.State == RunState.NeedsAttention)
            .GroupBy(r => new { r.Group, r.State })
            .Select(g => new { g.Key.Group, g.Key.State, Count = g.LongCount() })
            .ToListAsync(ct);
        return (Of(RunState.Planned), Of(RunState.NeedsAttention));

        Dictionary<string, long> Of(RunState state) => counts.Where(c => c.State == state).ToDictionary(c => c.Group, c => c.Count, StringComparer.Ordinal);
    }

    /// <summary>Deletes runs that were done or cancelled before <paramref name="cutoff"/>. History keeps their events.</summary>
    public Task<int> DeleteFinishedBeforeAsync(DateTimeOffset cutoff, CancellationToken ct)
        => db.ScheduledRuns
            .Where(r => (r.State == RunState.Done || r.State == RunState.Cancelled) && r.CompletedAt < cutoff)
            .ExecuteDeleteAsync(ct);

    private Task<int> StartedSinceAsync(string group, DateTimeOffset since, CancellationToken ct)
        => db.ScheduledRuns.CountAsync(r => r.Group == group && r.FirstStartedAt > since, ct);

    private async Task<List<Guid>> ClaimAsync(
        bool started, string group, int limit, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken ct)
        // Raw SQL passes values as they are, so in the form UtcMomentConverter stores.
        => await db.Database.SqlQueryRaw<Guid>(ClaimSql(started, db.Database.IsNpgsql()), group, now.UtcDateTime, leaseUntil.UtcDateTime, limit).ToListAsync(ct);

    /// <summary>
    /// SKIP LOCKED needs FOR UPDATE, which only Postgres has; SQLite serializes writers, so it needs neither. The
    /// NOT EXISTS reads unlocked rows, so an earlier run that another worker is claiming still holds back later ones.
    /// </summary>
    private static string ClaimSql(bool started, bool skipLocked) => $$"""
        UPDATE "ScheduledRuns" SET
            "LeaseUntil" = {2},
            "FirstStartedAt" = COALESCE("FirstStartedAt", {1}),
            "Failures" = "Failures" + CASE WHEN "LeaseUntil" IS NULL THEN 0 ELSE 1 END,
            "Attempts" = "Attempts" + 1
        WHERE "Id" IN (
            SELECT r."Id" FROM "ScheduledRuns" r
            WHERE r."Group" = {0} AND r."State" = 'Planned' AND r."ReadyAt" <= {1}
              AND r."FirstStartedAt" IS {{(started ? "NOT NULL" : "NULL")}}
              AND (r."LeaseUntil" IS NULL OR r."LeaseUntil" < {1})
              AND NOT EXISTS (
                SELECT 1 FROM "ScheduledRuns" o
                WHERE o."SubjectType" = r."SubjectType" AND o."SubjectId" = r."SubjectId" AND o."Id" <> r."Id" AND o."State" = 'Planned'
                  AND (o."LeaseUntil" >= {1}
                    OR (o."Group" = r."Group" AND o."ReadyAt" <= {1}
                      AND (o."ReadyAt" < r."ReadyAt" OR (o."ReadyAt" = r."ReadyAt" AND o."Id" < r."Id")))))
            ORDER BY r."ReadyAt", r."Id"
            LIMIT {3}
            {{(skipLocked ? "FOR UPDATE SKIP LOCKED" : "")}})
        RETURNING "Id" AS "Value"
        """;

    private IQueryable<ScheduledRun> Claimed(Guid id, int attempt)
        => db.ScheduledRuns.Where(r => r.Id == id && r.State == RunState.Planned && r.Attempts == attempt);

    private static string Truncate(string error)
        => error.Length <= ScheduledRun.LastErrorMaxLength ? error : error[..ScheduledRun.LastErrorMaxLength];
}
