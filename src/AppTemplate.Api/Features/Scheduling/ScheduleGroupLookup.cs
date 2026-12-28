using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Domain.Common.Scheduling;
using AppTemplate.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Scheduling;

/// <summary>A declared group with its state. <paramref name="IsStored"/> is false for a group that was never stopped.</summary>
internal sealed record LoadedGroup(ScheduleGroup Group, ScheduleGroupState State, bool IsStored);

internal static class ScheduleGroupLookup
{
    public static async Task<OneOf<LoadedGroup, ScheduleGroupNotFound>> Load(string name, ScheduleCatalog catalog, ActionContext ctx)
    {
        if (catalog.FindGroup(name) is not { } group)
        {
            return new ScheduleGroupNotFound(name, [.. catalog.Groups.Select(g => g.Name)]);
        }

        if (await ctx.Db.ScheduleGroupStates.FirstOrDefaultAsync(s => s.Name == name, ctx.CancellationToken) is { } stored)
        {
            return new LoadedGroup(group, stored, IsStored: true);
        }

        // Load must return a tracked record. Attached and not added, so releasing a group that runs stores nothing.
        var running = ScheduleGroupState.Running(ScheduleGroupStateId.From(ctx.NewId()), name);
        ctx.Db.Attach(running);
        return new LoadedGroup(group, running, IsStored: false);
    }
}
