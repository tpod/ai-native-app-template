using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common.Settings;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Scheduling;

public sealed record ListScheduleGroupsInput;

/// <param name="Setting">The setting that holds the value; <c>change_setting</c> changes it.</param>
public sealed record GroupLimitDto(int Value, string Setting);

/// <summary>A group of planned runs that share a limit. The counts cover every record, also those the caller may not see.</summary>
/// <param name="StateId">The id of its history, of type <c>ScheduleGroupState</c>; null when it was never stopped.</param>
/// <param name="StoppedAt">Since when it is stopped; null when it runs.</param>
/// <param name="PerDay">Null when the group has no daily limit.</param>
/// <param name="StartedLastHour">Counts towards <paramref name="PerHour"/>.</param>
/// <param name="Planned">The runs that wait for their date or for their turn, overdue ones included.</param>
/// <param name="Overdue">The runs that could start now and have not.</param>
/// <param name="Paused">The runs whose record is paused.</param>
/// <param name="NeedsAttention">The runs that wait for a person.</param>
public sealed record ScheduleGroupDto(
    string Name, string Label, Guid? StateId, bool Stopped, DateTimeOffset? StoppedAt, GroupLimitDto PerHour, GroupLimitDto? PerDay,
    int StartedLastHour, int Planned, int Overdue, int Paused, int NeedsAttention);

[Query(
    "list_schedule_groups",
    "List the groups of planned runs: whether each is stopped, how many runs may start in an hour and a day, and how many wait, are overdue, are paused or need attention. "
    + "The counts are totals over all records. list_scheduled_runs shows the runs themselves.",
    Permission = "schedule.read")]
public sealed class ListScheduleGroups(ScheduleCatalog catalog) : IQuery<ListScheduleGroupsInput, IReadOnlyList<ScheduleGroupDto>>
{
    public async Task<OneOf<IReadOnlyList<ScheduleGroupDto>>> Run(ListScheduleGroupsInput input, ActionContext ctx)
    {
        var now = ctx.Time.GetUtcNow();
        var hourAgo = now.AddHours(-1);
        var states = await ctx.Db.ScheduleGroupStates.AsNoTracking().ToDictionaryAsync(s => s.Name, ctx.CancellationToken);
        var open = (await ctx.Db.ScheduledRuns
                .Where(r => r.State == RunState.Planned || r.State == RunState.Paused || r.State == RunState.NeedsAttention)
                .GroupBy(r => new { r.Group, r.State, Overdue = r.State == RunState.Planned && r.ReadyAt <= now })
                .Select(g => new { g.Key.Group, g.Key.State, g.Key.Overdue, Count = g.Count() })
                .ToListAsync(ctx.CancellationToken))
            .ToLookup(c => c.Group, StringComparer.Ordinal);
        var started = await ctx.Db.ScheduledRuns
            .Where(r => r.FirstStartedAt > hourAgo)
            .GroupBy(r => r.Group)
            .Select(g => new { Group = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Group, g => g.Count, ctx.CancellationToken);

        List<ScheduleGroupDto> groups = [];
        foreach (var group in catalog.Groups)
        {
            var counts = open[group.Name].ToList();
            var state = states.GetValueOrDefault(group.Name);
            groups.Add(new ScheduleGroupDto(
                group.Name, group.Label, state?.Id.Value, state?.Stopped ?? false, state?.StoppedAt,
                await LimitOf(group.PerHour, ctx),
                group.PerDay is { } daily ? await LimitOf(daily, ctx) : null,
                started.GetValueOrDefault(group.Name),
                Planned: counts.Where(c => c.State == RunState.Planned).Sum(c => c.Count),
                Overdue: counts.Where(c => c.Overdue).Sum(c => c.Count),
                Paused: counts.Where(c => c.State == RunState.Paused).Sum(c => c.Count),
                NeedsAttention: counts.Where(c => c.State == RunState.NeedsAttention).Sum(c => c.Count)));
        }

        return groups;
    }

    private static async Task<GroupLimitDto> LimitOf(Setting<int> setting, ActionContext ctx) => new((await ctx.Settings.Get(setting)).Value, setting.Name);
}
