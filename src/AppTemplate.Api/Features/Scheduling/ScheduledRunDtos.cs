using AppTemplate.Api.Data;
using AppTemplate.Domain.Common.Scheduling;
using AppTemplate.Domain.Scheduling;

namespace AppTemplate.Api.Features.Scheduling;

/// <summary>One planned run, as a list shows it. It never holds the input.</summary>
/// <param name="SubjectType">The type of the record the run is about, which can differ from what the action changes.</param>
/// <param name="SubjectName">What people call that record. Null when its type has no names.</param>
/// <param name="Why">Why the action is planned.</param>
/// <param name="DueRule">Where the date comes from.</param>
/// <param name="NextAttemptAt">When it is tried next, when that is not <paramref name="DueAt"/>: it failed, or a business rule made it wait.</param>
/// <param name="PausedAt">Since when it does not wait for its date, because its record is paused. Null when it is not paused.</param>
/// <param name="CanRun">False when this version of the app has no such action, input or group any more; an open run then needs attention when it is due.</param>
/// <param name="CanManage">Whether the caller may cancel, move or retry it.</param>
public sealed record ScheduledRunDto(
    Guid Id, string SubjectType, string SubjectId, string? SubjectName, string Action, string Purpose, string Why, DateTimeOffset DueAt, string DueRule,
    DateTimeOffset? NextAttemptAt, string Group, RunState State, OnPause OnPause, DateTimeOffset? PausedAt, int Failures, string? LastErrorCode, string? LastError,
    bool CanRun, bool CanManage, DateTimeOffset? CompletedAt);

/// <summary>What stopping or releasing a group answers.</summary>
/// <param name="StoppedAt">Since when it is stopped; null when it runs.</param>
public sealed record ScheduleGroupStateDto(string Group, bool Stopped, DateTimeOffset? StoppedAt)
{
    internal static ScheduleGroupStateDto From(ScheduleGroupState state) => new(state.Name, state.Stopped, state.StoppedAt);
}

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
