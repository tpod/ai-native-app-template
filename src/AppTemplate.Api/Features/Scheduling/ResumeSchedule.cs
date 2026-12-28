using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Scheduling;

/// <param name="SubjectType">The type of the record, e.g. <c>User</c>. Case-insensitive.</param>
/// <param name="SubjectId">The id of the record.</param>
public sealed record ResumeScheduleInput(string SubjectType, string SubjectId);

[Action(
    "resume_schedule",
    "End the pause of one record. A run with onPause move_date gets a new date: from now, the waiting time that was left at the pause. "
    + "One with keep_date keeps its date, and starts soon when that has passed. The preview's summary names the dates. "
    + "Nothing changes when the record is not paused.",
    Permission = SchedulePermissions.Manage)]
public sealed class ResumeSchedule(IEnumerable<IManagesSchedule> managers, IEnumerable<IDueDateAdjuster> adjusters, IOptions<SettingsOptions> settings)
    : IMutation<ResumeScheduleInput, IAggregateRoot>
{
    private const int MaxNamedRuns = 5;

    private PausableSubject _subject = null!;
    private List<(ScheduledRun Run, DateTimeOffset? MovedTo)> _runs = [];
    private DateTimeOffset _now;

    public async Task<OneOf<IAggregateRoot, UnknownAggregateType, ScheduleSubjectNotFound, AuthForbidden, AuthRecordForbidden>> Load(ResumeScheduleInput input, ActionContext ctx)
    {
        var loaded = await PausableSubject.LoadManaged(input.SubjectType, input.SubjectId, ctx, managers);
        if (loaded.TryPickT0(out var subject, out _))
        {
            // The new dates are worked out here, because the summary names them.
            _subject = subject;
            _now = ctx.Time.GetUtcNow();
            var runs = await ctx.Db.ScheduledRuns
                .Where(r => r.SubjectType == subject.Type && r.SubjectId == subject.Id && r.State == RunState.Paused)
                .ToListAsync(ctx.CancellationToken);
            var adjuster = adjusters.SingleOrDefault();
            _runs = runs.ConvertAll(run => (run, DueDates.AfterPause(run, _now, settings.Value.Zone, adjuster)));
        }

        return loaded.MapT0(s => s.Root);
    }

    public Task<OneOf<Success>> Apply(IAggregateRoot target, ResumeScheduleInput input, ActionContext ctx)
    {
        if (_subject.Pause is { } pause)
        {
            ctx.Db.Remove(pause);
            foreach (var (run, movedTo) in _runs)
            {
                run.Resume(movedTo);
                if (movedTo is not null)
                {
                    // The new date counts from the save, and the token must not bind it.
                    ctx.ShowWhenSaved(run, nameof(ScheduledRun.DueAt));
                }
            }

            target.RaiseFrameworkEvent(new ScheduleResumed(_runs.Count));
        }

        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(IAggregateRoot target, ResumeScheduleInput input)
    {
        if (_subject.Pause is null)
        {
            return "This record is not paused; nothing changes.";
        }

        if (_runs.Count == 0)
        {
            return "Resume this record. Nothing is planned for it.";
        }

        var named = _runs.Select(r => (r.Run.Action, Date: r.MovedTo ?? r.Run.DueAt)).OrderBy(r => r.Date).Take(MaxNamedRuns).Select(r => $"'{r.Action}' {When(r.Date)}");
        var more = _runs.Count > MaxNamedRuns ? string.Create(CultureInfo.InvariantCulture, $", and {_runs.Count - MaxNamedRuns} more") : "";
        return $"Resume what is planned for this record: {string.Join(", ", named)}{more}.";
    }

    public object ToResult(IAggregateRoot target) => new ScheduleStatusDto(_subject.Type, _subject.Id, PausedAt: null, CanManage: true);

    private string When(DateTimeOffset date) => date <= _now
        ? "as soon as possible"
        : $"on {TimeZoneInfo.ConvertTime(date, settings.Value.Zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}";
}
