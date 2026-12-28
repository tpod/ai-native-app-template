using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Scheduling;

/// <summary>A planned run and the record it is about, both tracked: the record raises the run's events.</summary>
internal sealed record LoadedRun(ScheduledRun Run, IAggregateRoot Subject);

/// <summary>Loads a run for the actions that change one.</summary>
internal static class ScheduledRunLookup
{
    public static async Task<OneOf<LoadedRun, ScheduledRunNotFound>> LoadRun(Guid runId, ActionContext ctx)
    {
        var run = await ctx.Db.ScheduledRuns.FirstOrDefaultAsync(r => r.Id == runId, ctx.CancellationToken);
        return run is not null && await SubjectLoader.FindAsync(ctx.Db, run.SubjectType, run.SubjectId, ctx.CancellationToken) is { } subject
            ? new LoadedRun(run, subject)
            : new ScheduledRunNotFound(runId);
    }
}
