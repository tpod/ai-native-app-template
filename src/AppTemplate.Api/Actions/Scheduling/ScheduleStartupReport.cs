using AppTemplate.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// Logs the open runs that this build cannot run, so that a renamed action, a changed input or a removed group shows when
/// it is deployed and not when the run is due, perhaps months later.
/// </summary>
public sealed partial class ScheduleStartupReport(AppDbContext db, ScheduleCatalog catalog, ILogger<ScheduleStartupReport> logger)
{
    /// <summary>One error for each action, input version and group that does not fit.</summary>
    public async Task LogAsync(CancellationToken ct)
    {
        var kinds = await db.ScheduledRuns
            .Where(r => r.State == RunState.Planned || r.State == RunState.Paused || r.State == RunState.NeedsAttention)
            .GroupBy(r => new { r.Action, r.InputVersion, r.Group })
            .Select(g => new { g.Key.Action, g.Key.InputVersion, g.Key.Group, Count = g.Count() })
            .ToListAsync(ct);
        foreach (var kind in kinds.OrderBy(k => k.Action, StringComparer.Ordinal).ThenBy(k => k.InputVersion).ThenBy(k => k.Group, StringComparer.Ordinal))
        {
            if (catalog.ObstacleOf(kind.Action, kind.InputVersion, kind.Group) is { } obstacle)
            {
                LogCannotRun(kind.Count, kind.Action, kind.InputVersion, kind.Group, obstacle);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Count} planned runs of {Action} (input version {InputVersion}, group {Group}) cannot run with this build: {Obstacle}")]
    private partial void LogCannotRun(int count, string action, int inputVersion, string group, string obstacle);
}
