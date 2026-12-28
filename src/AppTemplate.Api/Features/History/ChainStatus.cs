namespace AppTemplate.Api.Features.History;

/// <summary>Works out from the steps of a chain whether it is over, and what comes next.</summary>
internal static class ChainStatus
{
    public static (ChainState State, int OpenSteps, string? NextAction, DateTimeOffset? NextAt) Of(IReadOnlyCollection<ChainStepDto> steps)
    {
        var open = steps.Count(s => s.State is ChainStepState.Working or ChainStepState.Retrying or ChainStepState.Planned or ChainStepState.Paused
            or ChainStepState.NeedsAttention);

        List<ChainStepDto> deciding = [.. steps.Where(s => s.State is ChainStepState.NeedsAttention or ChainStepState.GaveUp)];
        if (deciding.Count > 0)
        {
            return (ChainState.NeedsAttention, open, deciding.Select(s => s.Action).FirstOrDefault(a => a is not null), null);
        }

        deciding = [.. steps.Where(s => s.State is ChainStepState.Working or ChainStepState.Retrying)];
        if (deciding.Count > 0)
        {
            // While another handler has yet to run, that is next, and not the retry.
            var allRetry = deciding.TrueForAll(s => s.State == ChainStepState.Retrying);
            return (ChainState.Working, open, null, allRetry ? deciding.Min(s => s.NextAttemptAt) : null);
        }

        // A run that failed, or waits for a business rule, starts at its next attempt and not at its date.
        if (steps.Where(s => s.State == ChainStepState.Planned).MinBy(StartsAt) is { } next)
        {
            return (ChainState.Waiting, open, next.Action, StartsAt(next));
        }

        return steps.Where(s => s.State == ChainStepState.Paused).MinBy(s => s.DueAt) is { } paused
            ? (ChainState.Paused, open, paused.Action, null)
            : (ChainState.Finished, open, null, null);

        static DateTimeOffset? StartsAt(ChainStepDto step) => step.NextAttemptAt ?? step.DueAt;
    }
}
