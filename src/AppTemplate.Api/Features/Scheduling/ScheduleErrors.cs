using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Features.Scheduling;

[Error("schedule.run_not_found", ErrorKind.NotFound, "Planned run not found")]
public sealed record ScheduledRunNotFound(Guid RunId) : AppError
{
    public override string Message => $"There is no planned run {RunId}.";
    public override string Suggestion => "list_scheduled_runs shows each run with its id. Finished runs are deleted after a while; the history of the record keeps their events.";
    public override object? Details => new { runId = RunId };
}

[Error("schedule.subject_not_found", ErrorKind.NotFound, "Record not found")]
public sealed record ScheduleSubjectNotFound(string SubjectType, string SubjectId) : AppError
{
    public override string Message => $"There is no {SubjectType} with the id {SubjectId}.";
    public override string Suggestion => "Check the id with the tool that lists this type. list_scheduled_runs shows the subjectType and subjectId of each planned run.";
    public override object? Details => new { subjectType = SubjectType, subjectId = SubjectId };
}

[Error("schedule.group_not_found", ErrorKind.NotFound, "Schedule group not found")]
public sealed record ScheduleGroupNotFound(string Name, IReadOnlyList<string> Known) : AppError
{
    public override string Message => $"There is no schedule group '{Name}'.";
    public override string Suggestion => $"Use one of: {string.Join(", ", Known)}. list_schedule_groups describes them.";
    public override object? Details => new { group = Name, known = Known };
}

[Error("schedule.due_in_past", ErrorKind.Validation, "The date is in the past")]
public sealed record ScheduledRunDueInPast(DateTimeOffset DueAt) : AppError
{
    public override string Message => $"{DueAt:u} is in the past.";
    public override string Suggestion => "Give a later date, or leave dueAt out to run it as soon as possible.";
    public override object? Details => new { dueAt = DueAt };
}

/// <summary>The run is not in a state this action works on, or it changed since the attempt the caller names.</summary>
[Error("schedule.run_state", ErrorKind.Conflict, "The planned run is in another state")]
public sealed record ScheduledRunStateConflict(Guid RunId, RunState State, IReadOnlyList<RunState> Allowed) : AppError
{
    public override string Message => Allowed.Contains(State)
        ? $"Run {RunId} was changed or started again meanwhile."
        : $"Run {RunId} is in the state {State}; this works for {string.Join(" or ", Allowed)}.";

    public override string Suggestion => "Read the run again with list_scheduled_runs and decide from what it shows now.";
    public override object? Details => new { runId = RunId, state = State, allowed = Allowed };
}
