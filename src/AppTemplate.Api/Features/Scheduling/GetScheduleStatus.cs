using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Features.History;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.Scheduling;

/// <param name="SubjectType">The type of the record, e.g. <c>User</c>. Case-insensitive.</param>
/// <param name="SubjectId">The id of the record.</param>
public sealed record GetScheduleStatusInput(string SubjectType, string SubjectId);

/// <param name="PausedAt">Since when the record is paused; null when it is not.</param>
/// <param name="CanManage">Whether the caller may pause and resume it, and change its planned runs.</param>
public sealed record ScheduleStatusDto(string SubjectType, string SubjectId, DateTimeOffset? PausedAt, bool CanManage);

[Query(
    "get_schedule_status",
    "Say whether one record is paused, so that nothing planned for it starts, and whether the caller may pause or resume it. "
    + "list_scheduled_runs lists what is planned.",
    Permission = "schedule.read")]
public sealed class GetScheduleStatus(IEnumerable<IManagesSchedule> managers) : IQuery<GetScheduleStatusInput, ScheduleStatusDto>
{
    public async Task<OneOf<ScheduleStatusDto, UnknownAggregateType, ScheduleSubjectNotFound, AuthForbidden, AuthRecordForbidden>> Run(GetScheduleStatusInput input, ActionContext ctx)
    {
        if (!AggregateTypes.FindReadable(ctx, input.SubjectType).TryPickT0(out var type, out var error))
        {
            return error.Match<OneOf<ScheduleStatusDto, UnknownAggregateType, ScheduleSubjectNotFound, AuthForbidden, AuthRecordForbidden>>(
                unknown => unknown, forbidden => forbidden);
        }

        var id = PausableSubject.Normalize(input.SubjectId);
        if (await AggregateTypes.FindForbidden(ctx, type, id) is { } recordForbidden)
        {
            return recordForbidden;
        }

        if (await SubjectLoader.FindAsync(ctx.Db, type.Name, id, ctx.CancellationToken) is null)
        {
            return new ScheduleSubjectNotFound(type.Name, input.SubjectId);
        }

        var pausedAt = await ctx.Db.SchedulePauses.AsNoTracking()
            .Where(p => p.SubjectType == type.Name && p.SubjectId == id)
            .Select(p => (DateTimeOffset?)p.PausedAt)
            .FirstOrDefaultAsync(ctx.CancellationToken);
        var manageable = await ScheduledRunLookup.ManageableAsync([(type.Name, id)], ctx, managers);
        return new ScheduleStatusDto(type.Name, id, pausedAt, manageable.Count > 0);
    }
}
