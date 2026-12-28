using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Scheduling;

/// <param name="RunId">The id of the run, from <c>list_scheduled_runs</c>.</param>
/// <param name="DueAt">The new date and time, with an offset. Omitted: as soon as possible.</param>
public sealed record MoveScheduledRunInput(Guid RunId, DateTimeOffset? DueAt = null);

[Action(
    "move_scheduled_run",
    "Give a planned run another date, or leave dueAt out to run it as soon as possible, within the limit of its group. "
    + "Works for a run that needs attention too: it is then planned again.",
    Permission = SchedulePermissions.Manage)]
public sealed class MoveScheduledRun(IEnumerable<IManagesSchedule> managers) : IMutation<MoveScheduledRunInput, IAggregateRoot>
{
    private const string Rule = "Moved by hand";

    private ScheduledRun _run = null!;

    public async Task<OneOf<IAggregateRoot, ScheduledRunNotFound, ScheduledRunStateConflict, AuthForbidden, AuthRecordForbidden>> Load(MoveScheduledRunInput input, ActionContext ctx)
        => (await ScheduledRunLookup.LoadManaged(input.RunId, ctx, managers, RunState.Planned, RunState.NeedsAttention)).MapT0(loaded =>
        {
            _run = loaded.Run;
            return loaded.Subject;
        });

    public Task<OneOf<Success, ScheduledRunDueInPast>> Apply(IAggregateRoot target, MoveScheduledRunInput input, ActionContext ctx)
    {
        var now = ctx.Time.GetUtcNow();
        if (input.DueAt is { } chosen && chosen < now)
        {
            return Task.FromResult<OneOf<Success, ScheduledRunDueInPast>>(new ScheduledRunDueInPast(chosen));
        }

        _run.Move(input.DueAt?.ToUniversalTime() ?? now, Rule);
        if (input.DueAt is null)
        {
            // Now is another moment at execute than at preview, and that must not make the preview stale.
            ctx.ShowWhenSaved(_run, nameof(ScheduledRun.DueAt));
        }

        target.RaiseFrameworkEvent(new ScheduledRunMoved(_run.Id, _run.Action, _run.Purpose, input.DueAt?.ToUniversalTime(), _run.DueRule));
        return Task.FromResult<OneOf<Success, ScheduledRunDueInPast>>(new Success());
    }

    public string Summarize(IAggregateRoot target, MoveScheduledRunInput input)
        => input.DueAt is null ? $"Run the planned '{_run.Action}' as soon as possible." : $"Give the planned '{_run.Action}' another date.";

    public object ToResult(IAggregateRoot target) => ChangedRunDto.From(_run);
}
