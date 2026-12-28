namespace AppTemplate.Api.Actions.Telemetry;

/// <summary>
/// Span and tag names for planned runs. Spans use <see cref="ActionTelemetry.Source"/>, so ServiceDefaults already
/// exports them. One span per attempt, named <c>schedule run {purpose}</c>, linked to the trace of the execute that
/// planned the run.
/// </summary>
public static class SchedulerTelemetry
{
    public const string SpanPrefix = "schedule run ";

    public const string TagRunId = "schedule.run_id";
    public const string TagGroup = "schedule.group";
    public const string TagAttempt = "schedule.attempt";
    public const string TagOutcome = "schedule.outcome";

    public const string OutcomeDone = "done";
    public const string OutcomeRetry = "retry";
    public const string OutcomeWait = "wait";
    public const string OutcomeNeedsAttention = "needs_attention";
}
