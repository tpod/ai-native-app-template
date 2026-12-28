using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Scheduling;

/// <param name="Attempt">The attempt that failed. The run must still be at it, so an old failure never stops a new plan.</param>
/// <param name="ErrorCode">The code of the error that stopped the run.</param>
/// <param name="Error">What went wrong, in words. Stored on the run and not in history.</param>
public sealed record FlagScheduledRunInput(Guid RunId, int Attempt, string ErrorCode, string Error);

[Action(
    "flag_scheduled_run",
    "Stop trying a planned run until a person decides: it then needs attention, and somebody retries, moves or cancels it. "
    + "The scheduler does this itself when a run cannot proceed.",
    Permission = SchedulePermissions.Control)]
public sealed class FlagScheduledRun : IMutation<FlagScheduledRunInput, IAggregateRoot>
{
    private ScheduledRun _run = null!;

    public async Task<OneOf<IAggregateRoot, ScheduledRunNotFound, ScheduledRunStateConflict>> Load(FlagScheduledRunInput input, ActionContext ctx)
    {
        if (!(await ScheduledRunLookup.LoadRun(input.RunId, ctx)).TryPickT0(out var loaded, out var notFound))
        {
            return notFound;
        }

        _run = loaded.Run;
        return _run.State == RunState.Planned && _run.Attempts == input.Attempt
            ? OneOf<IAggregateRoot, ScheduledRunNotFound, ScheduledRunStateConflict>.FromT0(loaded.Subject)
            : new ScheduledRunStateConflict(_run.Id, _run.State, [RunState.Planned]);
    }

    public Task<OneOf<Success>> Apply(IAggregateRoot target, FlagScheduledRunInput input, ActionContext ctx)
    {
        _run.Flag(input.ErrorCode, input.Error);
        target.RaiseFrameworkEvent(new ScheduledRunNeedsAttention(_run.Id, _run.Action, _run.Purpose, input.ErrorCode));
        return Task.FromResult<OneOf<Success>>(new Success());
    }

    public string Summarize(IAggregateRoot target, FlagScheduledRunInput input)
        => $"Stop trying the planned '{_run.Action}' until a person decides.";

    public object ToResult(IAggregateRoot target) => ChangedRunDto.From(_run);
}
