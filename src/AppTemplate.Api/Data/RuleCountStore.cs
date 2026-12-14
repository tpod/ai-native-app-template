using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Data;

/// <summary>Refusals and overrides of one period, by rule id.</summary>
public sealed record RuleCounts(ILookup<string, RefusalCount> Refusals, IReadOnlyDictionary<string, int> Overrides);

/// <param name="Channel"><c>http</c>, <c>mcp</c> or <c>in_process</c>.</param>
public sealed record RefusalCount(string RuleId, string Action, string Channel, int Count);

/// <summary>
/// Counts how often business rules refuse an action. Besides the pipeline and <see cref="OutboxStore"/> it is the only
/// code that changes rows (<c>StateChangeTests</c> allows it by name): the counters are a statistic, not business state.
/// </summary>
public sealed class RuleCountStore(AppDbContext db)
{
    /// <summary>Adds one refusal. A single statement on both providers, so simultaneous refusals are all counted.</summary>
    public Task CountRefusalAsync(string ruleId, string action, string channel, DateOnly day, CancellationToken ct)
        => db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "RuleRefusals" ("RuleId", "Action", "Channel", "Day", "Count") VALUES ({ruleId}, {action}, {channel}, {day}, 1)
            ON CONFLICT ("RuleId", "Action", "Channel", "Day") DO UPDATE SET "Count" = "RuleRefusals"."Count" + 1
            """, ct);

    /// <summary>The counts from the start of <paramref name="from"/> (UTC) until now.</summary>
    public async Task<RuleCounts> SinceAsync(DateOnly from, CancellationToken ct)
    {
        var refusals = await db.RuleRefusals.Where(r => r.Day >= from)
            .GroupBy(r => new { r.RuleId, r.Action, r.Channel })
            .OrderBy(g => g.Key.Action).ThenBy(g => g.Key.Channel)
            .Select(g => new RefusalCount(g.Key.RuleId, g.Key.Action, g.Key.Channel, g.Sum(r => r.Count)))
            .ToListAsync(ct);

        // Raw SQL: EF's SQLite provider cannot translate DateTimeOffset comparisons.
        var start = new DateTimeOffset(from, TimeOnly.MinValue, TimeSpan.Zero);
        var overrides = await db.RuleOverrides.FromSql($"""SELECT * FROM "RuleOverrides" WHERE "OccurredAt" >= {start}""")
            .GroupBy(o => o.RuleId)
            .Select(g => new { RuleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(o => o.RuleId, o => o.Count, StringComparer.Ordinal, ct);

        return new(refusals.ToLookup(r => r.RuleId, StringComparer.Ordinal), overrides);
    }
}
