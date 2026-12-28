using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Scheduling;

/// <param name="Group">The name of the group, from <c>list_schedule_groups</c>.</param>
public sealed record ReleaseScheduleGroupInput(string Group);

[Action(
    "release_schedule_group",
    "End the stop of a schedule group. What became due meanwhile starts within the group's limit, oldest first; the preview's summary says how many runs and about how long they take.",
    Permission = SchedulePermissions.Control)]
public sealed class ReleaseScheduleGroup(ScheduleCatalog catalog) : IMutation<ReleaseScheduleGroupInput, ScheduleGroupState>
{
    private LoadedGroup _loaded = null!;
    private string _backlog = "";

    public async Task<OneOf<ScheduleGroupState, ScheduleGroupNotFound>> Load(ReleaseScheduleGroupInput input, ActionContext ctx)
    {
        if (!(await ScheduleGroupLookup.Load(input.Group, catalog, ctx)).TryPickT0(out var loaded, out var notFound))
        {
            return notFound;
        }

        _loaded = loaded;
        if (loaded.State.Stopped)
        {
            var now = ctx.Time.GetUtcNow();
            var overdue = await ctx.Db.ScheduledRuns.CountAsync(r => r.Group == input.Group && r.State == RunState.Planned && r.ReadyAt <= now, ctx.CancellationToken);
            var perHour = await ctx.Settings.Get(loaded.Group.PerHour);
            int? perDay = loaded.Group.PerDay is { } daily ? (await ctx.Settings.Get(daily)).Value : null;
            _backlog = Backlog(overdue, perHour.Value, perDay);
        }

        return loaded.State;
    }

    public Task<OneOf<Success>> Apply(ScheduleGroupState target, ReleaseScheduleGroupInput input, ActionContext ctx)
    {
        target.Release();
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    // The number changes by itself, so it is only here, where the token does not bind it.
    public string Summarize(ScheduleGroupState target, ReleaseScheduleGroupInput input)
        => target.Stopped
            ? $"Release '{_loaded.Group.Label}'. {_backlog}"
            : $"'{_loaded.Group.Label}' is not stopped; nothing changes.";

    public object ToResult(ScheduleGroupState target) => ScheduleGroupStateDto.From(target);

    private static string Backlog(int overdue, int perHour, int? perDay)
    {
        if (overdue == 0)
        {
            return "Nothing is overdue.";
        }

        var runs = overdue == 1 ? "1 run is overdue" : string.Create(CultureInfo.InvariantCulture, $"{overdue} runs are overdue");
        if (perDay is { } daily && overdue > daily)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{runs}; at {daily} a day they take about {Math.Ceiling((double)overdue / daily)} days.");
        }

        return overdue <= perHour
            ? $"{runs} and may start at once."
            : string.Create(CultureInfo.InvariantCulture, $"{runs}; at {perHour} an hour they take about {Math.Ceiling((double)overdue / perHour)} hours.");
    }
}
