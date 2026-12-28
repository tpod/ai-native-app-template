using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Scheduling;

/// <summary>A planned run and the record it is about, both tracked: the record raises the run's events.</summary>
internal sealed record LoadedRun(ScheduledRun Run, IAggregateRoot Subject);

/// <summary>Loads a run for the actions that change one.</summary>
internal static class ScheduledRunLookup
{
    /// <summary>A run without any check of who asks: for the scheduler's own action.</summary>
    public static async Task<OneOf<LoadedRun, ScheduledRunNotFound>> LoadRun(Guid runId, ActionContext ctx)
    {
        var run = await ctx.Db.ScheduledRuns.FirstOrDefaultAsync(r => r.Id == runId, ctx.CancellationToken);
        return run is not null && await SubjectLoader.FindAsync(ctx.Db, run.SubjectType, run.SubjectId, ctx.CancellationToken) is { } subject
            ? new LoadedRun(run, subject)
            : new ScheduledRunNotFound(runId);
    }

    /// <summary>
    /// A run that the caller may change, in one of these states. The permission of the action says nothing about the
    /// record, so this asks for the read permission of its type and for <see cref="IManagesSchedule"/>. The pipeline
    /// refuses a record outside the caller's access groups before anything about the run is answered.
    /// </summary>
    public static async Task<OneOf<LoadedRun, ScheduledRunNotFound, ScheduledRunStateConflict, AuthForbidden, AuthRecordForbidden>> LoadManaged(
        Guid runId, ActionContext ctx, IEnumerable<IManagesSchedule> managers, params RunState[] allowed)
    {
        if (!(await LoadRun(runId, ctx)).TryPickT0(out var loaded, out var notFound))
        {
            return notFound;
        }

        var (run, subject) = loaded;
        var permission = AggregateReadPermissions.Of(subject.GetType());
        if (ctx.User is { } user && !user.Can(permission))
        {
            return AuthForbidden.For(permission, user);
        }

        if (!(await ManageableAsync([(run.SubjectType, run.SubjectId)], ctx, managers)).Contains((run.SubjectType, run.SubjectId)))
        {
            return new AuthRecordForbidden(run.SubjectType, run.SubjectId);
        }

        return allowed.Contains(run.State) ? loaded : new ScheduledRunStateConflict(run.Id, run.State, allowed);
    }

    /// <summary>The records among these, which the caller may see, whose runs the caller may change.</summary>
    public static async Task<HashSet<(string Type, string Id)>> ManageableAsync(
        IReadOnlyCollection<(string Type, string Id)> subjects, ActionContext ctx, IEnumerable<IManagesSchedule> managers)
    {
        if (ctx.User is not { } user)
        {
            return [.. subjects];
        }

        if (!user.Can(SchedulePermissions.Manage))
        {
            return [];
        }

        HashSet<(string, string)> manageable = [];
        foreach (var type in subjects.Distinct().GroupBy(s => s.Type))
        {
            List<string> ids = [.. type.Select(s => s.Id)];
            IEnumerable<string> allowed = managers.FirstOrDefault(m => m.SubjectType == type.Key) is { } manager
                ? await manager.Manageable(ids, ctx)
                : ids;
            manageable.UnionWith(allowed.Select(id => (type.Key, id)));
        }

        return manageable;
    }
}
