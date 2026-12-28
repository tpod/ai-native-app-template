namespace AppTemplate.Domain.Common.Scheduling;

/// <summary>
/// An event that gives a planned run its date. Its history row becomes the cause of what the run does later.
/// </summary>
public interface IPlansRun
{
    Guid RunId { get; }
}

// Raised on the record the run is about. No payload holds the run's input or why it was planned, because more people
// may read a record's history than those texts were written for. None is an IWebhookEvent.

/// <param name="DueAt">Null when the date counts from the moment of the save; <paramref name="DueRule"/> says how.</param>
[Event("schedule.run_planned", 1)]
public sealed record ScheduledRunPlanned(Guid RunId, string Action, string Purpose, DateTimeOffset? DueAt, string DueRule) : IDomainEvent, IPlansRun;

/// <summary>An open run was planned again or moved: another date, or something else about it.</summary>
/// <param name="DueAt">Null when the date counts from the moment of the save; <paramref name="DueRule"/> says how.</param>
[Event("schedule.run_moved", 1)]
public sealed record ScheduledRunMoved(Guid RunId, string Action, string Purpose, DateTimeOffset? DueAt, string DueRule) : IDomainEvent, IPlansRun;

[Event("schedule.run_cancelled", 1)]
public sealed record ScheduledRunCancelled(Guid RunId, string Action, string Purpose) : IDomainEvent;

/// <summary>Nothing planned for the record starts until it resumes.</summary>
/// <param name="Runs">How many runs were waiting.</param>
[Event("schedule.paused", 1)]
public sealed record SchedulePaused(int Runs) : IDomainEvent;

/// <param name="Runs">How many runs wait again.</param>
[Event("schedule.resumed", 1)]
public sealed record ScheduleResumed(int Runs) : IDomainEvent;

/// <summary>A person let a run that needed attention try again.</summary>
[Event("schedule.run_retried", 1)]
public sealed record ScheduledRunRetried(Guid RunId, string Action, string Purpose) : IDomainEvent;

/// <summary>The run did not succeed and is not tried again until a person decides.</summary>
/// <param name="ErrorCode">The text of the error is not here: it can hold values of the record.</param>
[Event("schedule.run_needs_attention", 1)]
public sealed record ScheduledRunNeedsAttention(Guid RunId, string Action, string Purpose, string ErrorCode) : IDomainEvent;
