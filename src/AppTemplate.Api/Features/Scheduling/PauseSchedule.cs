using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Scheduling;

/// <param name="SubjectType">The type of the record, e.g. <c>User</c>. Case-insensitive.</param>
/// <param name="SubjectId">The id of the record.</param>
public sealed record PauseScheduleInput(string SubjectType, string SubjectId);

[Action(
    "pause_schedule",
    "Pause everything that is planned for one record: nothing starts until resume_schedule, also not what is planned meanwhile. "
    + "Each run says in onPause what happens to its date: move_date gives it the waiting time that was left, keep_date leaves it. "
    + "A run that needs attention stays as it is. Nothing changes when the record is paused already.",
    Permission = SchedulePermissions.Manage)]
public sealed class PauseSchedule(IEnumerable<IManagesSchedule> managers) : IMutation<PauseScheduleInput, IAggregateRoot>
{
    private PausableSubject _subject = null!;
    private DateTimeOffset _pausedAt;

    public async Task<OneOf<IAggregateRoot, UnknownAggregateType, ScheduleSubjectNotFound, AuthForbidden, AuthRecordForbidden>> Load(PauseScheduleInput input, ActionContext ctx)
        => (await PausableSubject.LoadManaged(input.SubjectType, input.SubjectId, ctx, managers)).MapT0(subject =>
        {
            _subject = subject;
            return subject.Root;
        });

    public async Task<OneOf<Success>> Apply(IAggregateRoot target, PauseScheduleInput input, ActionContext ctx)
    {
        if (_subject.Pause is not null)
        {
            return new Success();
        }

        var now = ctx.Time.GetUtcNow();
        _pausedAt = now;
        ctx.Db.Add(new SchedulePause(_subject.Type, _subject.Id, now));
        var runs = await ctx.Db.ScheduledRuns
            .Where(r => r.SubjectType == _subject.Type && r.SubjectId == _subject.Id && r.State == RunState.Planned)
            .ToListAsync(ctx.CancellationToken);
        runs.ForEach(run => run.Pause(now));
        target.RaiseFrameworkEvent(new SchedulePaused(runs.Count));
        return new Success();
    }

    public string Summarize(IAggregateRoot target, PauseScheduleInput input)
        => _subject.Pause is { } pause
            ? string.Create(CultureInfo.InvariantCulture, $"This record has been paused since {pause.PausedAt:yyyy-MM-dd}; nothing changes.")
            : "Pause everything that is planned for this record.";

    public object ToResult(IAggregateRoot target) => new ScheduleStatusDto(_subject.Type, _subject.Id, _subject.Pause?.PausedAt ?? _pausedAt, CanManage: true);
}
