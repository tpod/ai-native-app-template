using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Api.Features.Scheduling;

/// <summary>A tracked record, and its pause when it is paused.</summary>
internal sealed record PausableSubject(IAggregateRoot Root, string Type, string Id, SchedulePause? Pause)
{
    /// <summary>
    /// A record whose planned runs the caller may change. The pipeline refuses one outside the caller's access groups
    /// before anything else about it is answered.
    /// </summary>
    public static async Task<OneOf<PausableSubject, UnknownAggregateType, ScheduleSubjectNotFound, AuthForbidden, AuthRecordForbidden>> LoadManaged(
        string typeName, string givenId, ActionContext ctx, IEnumerable<IManagesSchedule> managers)
    {
        if (!AggregateTypes.FindReadable(ctx, typeName).TryPickT0(out var type, out var error))
        {
            return error.Match<OneOf<PausableSubject, UnknownAggregateType, ScheduleSubjectNotFound, AuthForbidden, AuthRecordForbidden>>(
                unknown => unknown, forbidden => forbidden);
        }

        var id = Normalize(givenId);
        if (await SubjectLoader.FindAsync(ctx.Db, type.Name, id, ctx.CancellationToken) is not { } root)
        {
            return new ScheduleSubjectNotFound(type.Name, givenId);
        }

        if (!(await ScheduledRunLookup.ManageableAsync([(type.Name, id)], ctx, managers)).Contains((type.Name, id)))
        {
            return new AuthRecordForbidden(type.Name, id);
        }

        return new PausableSubject(root, type.Name, id, await ctx.Db.SchedulePauses.FindAsync([type.Name, id], ctx.CancellationToken));
    }

    /// <summary>The id as history stores it.</summary>
    public static string Normalize(string id) => Guid.TryParse(id, out var guid) ? guid.ToString("D") : id;
}
