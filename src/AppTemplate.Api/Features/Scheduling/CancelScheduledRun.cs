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
public sealed record CancelScheduledRunInput(Guid RunId);

[Action(
    "cancel_scheduled_run",
    "Cancel a planned run, so that its action does not happen. It cannot be brought back; the action that planned it can plan a new one. "
    + "To only change the date, use move_scheduled_run.",
    Permission = SchedulePermissions.Manage,
    Destructive = true)]
public sealed class CancelScheduledRun(IEnumerable<IManagesSchedule> managers) : IMutation<CancelScheduledRunInput, IAggregateRoot>
{
    private ScheduledRun _run = null!;

    public async Task<OneOf<IAggregateRoot, ScheduledRunNotFound, ScheduledRunStateConflict, AuthForbidden, AuthRecordForbidden>> Load(CancelScheduledRunInput input, ActionContext ctx)
        => (await ScheduledRunLookup.LoadManaged(input.RunId, ctx, managers, RunState.Planned, RunState.Paused, RunState.NeedsAttention)).MapT0(loaded =>
        {
            _run = loaded.Run;
            return loaded.Subject;
        });

    public Task<OneOf<Success>> Apply(IAggregateRoot target, CancelScheduledRunInput input, ActionContext ctx)
    {
        _run.Cancel(ctx.Time.GetUtcNow());
        target.RaiseFrameworkEvent(new ScheduledRunCancelled(_run.Id, _run.Action, _run.Purpose));
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(IAggregateRoot target, CancelScheduledRunInput input) => $"Cancel the planned '{_run.Action}'.";

    public object ToResult(IAggregateRoot target) => ChangedRunDto.From(_run);
}
