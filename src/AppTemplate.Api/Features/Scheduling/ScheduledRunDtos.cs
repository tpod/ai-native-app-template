using AppTemplate.Api.Data;

namespace AppTemplate.Api.Features.Scheduling;

/// <summary>What an action on a planned run answers: the run as it is now. It never holds the input.</summary>
/// <param name="ReadyAt">When it starts next; later than <paramref name="DueAt"/> after a failure. Null when it is not planned.</param>
public sealed record ChangedRunDto(
    Guid Id, string SubjectType, string SubjectId, string Action, string Purpose, RunState State, DateTimeOffset DueAt, string DueRule,
    DateTimeOffset? ReadyAt, string? LastErrorCode, string? LastError)
{
    internal static ChangedRunDto From(ScheduledRun run) => new(
        run.Id, run.SubjectType, run.SubjectId, run.Action, run.Purpose, run.State, run.DueAt, run.DueRule,
        run.State == RunState.Planned ? run.ReadyAt : null, run.LastErrorCode, run.LastError);
}
