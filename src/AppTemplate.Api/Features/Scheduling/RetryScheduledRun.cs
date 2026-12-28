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
public sealed record RetryScheduledRunInput(Guid RunId);

[Action(
    "retry_scheduled_run",
    "Try a planned run again that needs attention, once what stopped it is solved; lastError in list_scheduled_runs says what that was. "
    + "It starts soon, within the limit of its group, and its date stays.",
    Permission = SchedulePermissions.Manage)]
public sealed class RetryScheduledRun(IEnumerable<IManagesSchedule> managers) : IMutation<RetryScheduledRunInput, IAggregateRoot>
{
    private ScheduledRun _run = null!;

    public async Task<OneOf<IAggregateRoot, ScheduledRunNotFound, ScheduledRunStateConflict, AuthForbidden, AuthRecordForbidden>> Load(RetryScheduledRunInput input, ActionContext ctx)
        => (await ScheduledRunLookup.LoadManaged(input.RunId, ctx, managers, RunState.NeedsAttention)).MapT0(loaded =>
        {
            _run = loaded.Run;
            return loaded.Subject;
        });

    public async Task<OneOf<Success>> Apply(IAggregateRoot target, RetryScheduledRunInput input, ActionContext ctx)
    {
        _run.Retry(ctx.Time.GetUtcNow());
        await ctx.Planner.PauseWithRecordAsync(_run);
        target.RaiseFrameworkEvent(new ScheduledRunRetried(_run.Id, _run.Action, _run.Purpose));
        return new Success();
    }

    public string Summarize(IAggregateRoot target, RetryScheduledRunInput input) => $"Try the planned '{_run.Action}' again.";

    public object ToResult(IAggregateRoot target) => ChangedRunDto.From(_run);
}
