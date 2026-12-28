using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;

namespace AppTemplate.Api.Data;

/// <summary>What a run is to do, and when. The part of a <see cref="ScheduledRun"/> that a new plan replaces.</summary>
/// <param name="Input">JSON, as the action's input version has it.</param>
/// <param name="DueRule">Where the date comes from, in words.</param>
/// <param name="LocalTime">Set when the date was chosen as a time on the wall clock in <paramref name="TimeZone"/>.</param>
public sealed record ScheduledCall(
    string Action, int InputVersion, string Input, string Group, string Why, DateTimeOffset DueAt, string DueRule, TimeOnly? LocalTime, string? TimeZone, OnPause OnPause);

/// <summary>
/// One action planned for a later time. It belongs to the record it is about, its subject, which raises its events.
/// Actions change it, and mark it done in the save of the action it runs; <c>ScheduledRunStore</c> keeps the claims.
/// </summary>
/// <remarks>
/// <see cref="State"/> and <see cref="Attempts"/> are concurrency tokens. Each change by an action raises
/// <see cref="Attempts"/> and drops the lease, so a worker that is still busy with an older claim can neither save its
/// effect nor settle the row.
/// </remarks>
public sealed class ScheduledRun : IOwnedBySubject
{
    public const int NameMaxLength = 200;
    public const int WhyMaxLength = 500;
    public const int DueRuleMaxLength = 200;
    public const int LastErrorMaxLength = 2000;

    /// <summary>Added to the rule of a date that a pause moved, or the rule would no longer lead to the date.</summary>
    private const string PausedRule = ", not counting the time it was paused";

    // EF only.
    private ScheduledRun()
    {
        SubjectType = null!;
        SubjectId = null!;
        Purpose = null!;
        Action = null!;
        Input = null!;
        Group = null!;
        Why = null!;
        DueRule = null!;
    }

    public Guid Id { get; private set; }

    public string SubjectType { get; private set; }

    public string SubjectId { get; private set; }

    /// <summary>What the run is for. A record has at most one open run per purpose.</summary>
    public string Purpose { get; private set; }

    /// <summary>Set while the run is open, and unique, so a finished run makes room for the next one.</summary>
    [Bookkeeping]
    public string? OpenKey { get; private set; }

    /// <summary>The history row of the change that planned or last moved the run: the cause of what it does.</summary>
    [Bookkeeping]
    public long PlannedByHistoryId { get; private set; }

    public HistoryEntry? PlannedBy { get; private set; }

    public string Action { get; private set; }

    public int InputVersion { get; private set; }

    public string Input { get; private set; }

    public string Group { get; private set; }

    public string Why { get; private set; }

    public string DueRule { get; private set; }

    /// <summary>The date people see. A retry moves <see cref="ReadyAt"/> and not this.</summary>
    public DateTimeOffset DueAt { get; private set; }

    public TimeOnly? LocalTime { get; private set; }

    public string? TimeZone { get; private set; }

    public OnPause OnPause { get; private set; }

    public RunState State { get; private set; }

    /// <summary>When the run may start next.</summary>
    [Bookkeeping]
    public DateTimeOffset ReadyAt { get; private set; }

    /// <summary>When a worker first took the run since it was planned or moved. The group's limit counts it.</summary>
    [Bookkeeping]
    public DateTimeOffset? FirstStartedAt { get; private set; }

    /// <summary>Counts claims and changes. It says which claim or change is the latest, not how often the run failed.</summary>
    [Bookkeeping]
    public int Attempts { get; private set; }

    [Bookkeeping]
    public int Failures { get; private set; }

    [Bookkeeping]
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>Why it last did not succeed, for people. It can hold values of the record, so events never carry it.</summary>
    [Bookkeeping]
    public string? LastError { get; private set; }

    /// <summary>The error code that goes with <see cref="LastError"/>.</summary>
    [Bookkeeping]
    public string? LastErrorCode { get; private set; }

    /// <summary>When the run was done or cancelled.</summary>
    [Bookkeeping]
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>The execution that did the run, as on its history rows.</summary>
    [Bookkeeping]
    public Guid? ExecutionId { get; private set; }

    /// <summary>When the wait stopped: at the pause, or when it was planned or moved during one. Null when not paused.</summary>
    [WhenSaved]
    public DateTimeOffset? PausedAt { get; private set; }

    public bool IsOpen => State is RunState.Planned or RunState.Paused or RunState.NeedsAttention;

    public static ScheduledRun Plan(Guid id, string subjectType, string subjectId, string purpose, ScheduledCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        var run = new ScheduledRun { Id = id, SubjectType = subjectType, SubjectId = subjectId, Purpose = purpose };
        run.OpenKey = KeyOf(subjectType, subjectId, purpose);
        run.Set(call);
        return run;
    }

    /// <summary>The value of <see cref="OpenKey"/> for the open run of a record and purpose.</summary>
    public static string KeyOf(string subjectType, string subjectId, string purpose) => $"{subjectType}|{subjectId}|{purpose}";

    /// <summary>Replaces what an open run does and when. False when it already was exactly that.</summary>
    public bool Replan(ScheduledCall call)
    {
        ArgumentNullException.ThrowIfNull(call);
        RequireOpen();
        if (State != RunState.NeedsAttention && call == new ScheduledCall(Action, InputVersion, Input, Group, Why, DueAt, DueRule, LocalTime, TimeZone, OnPause))
        {
            return false;
        }

        Set(call);
        StartOver();
        return true;
    }

    public void Cancel(DateTimeOffset now)
    {
        RequireOpen();
        End(RunState.Cancelled, now);
    }

    /// <summary>Gives the run another date, chosen as a moment: it no longer follows a time on the wall clock.</summary>
    public void Move(DateTimeOffset dueAt, string rule)
    {
        RequireOpen();
        (DueAt, DueRule, LocalTime, TimeZone) = (dueAt, rule, null, null);
        StartOver();
        ReadyAt = dueAt;
    }

    /// <summary>Lets a run that needs attention start again now. Its date stays.</summary>
    public void Retry(DateTimeOffset now)
    {
        RequireOpen();
        StartOver();
        ReadyAt = now;
    }

    /// <summary>Stops the wait, because the record is paused.</summary>
    public void Pause(DateTimeOffset now)
    {
        Require(RunState.Planned);
        (State, PausedAt) = (RunState.Paused, now);
        Supersede();
    }

    /// <summary>
    /// The date a paused run gets when its record resumes now. With <see cref="OnPause.MoveDate"/> the time that was left at
    /// the pause starts again. Null when the date stays: with <see cref="OnPause.KeepDate"/>, or when it was overdue already.
    /// </summary>
    public DateTimeOffset? MovedDate(DateTimeOffset now)
    {
        Require(RunState.Paused);
        var left = DueAt - PausedAt!.Value;
        return OnPause == OnPause.MoveDate && left > TimeSpan.Zero ? now + left : null;
    }

    /// <summary>Goes on waiting. A run whose date has passed is due at once.</summary>
    /// <param name="movedTo">The new date; null leaves it.</param>
    public void Resume(DateTimeOffset? movedTo)
    {
        Require(RunState.Paused);
        if (movedTo is { } date)
        {
            DueAt = date;
            if (!DueRule.EndsWith(PausedRule, StringComparison.Ordinal) && DueRule.Length + PausedRule.Length <= DueRuleMaxLength)
            {
                DueRule += PausedRule;
            }
        }

        (State, PausedAt, ReadyAt, FirstStartedAt) = (RunState.Planned, null, DueAt, null);
        Supersede();
    }

    /// <summary>Stops trying until a person decides.</summary>
    public void Flag(string errorCode, string error)
    {
        ArgumentNullException.ThrowIfNull(error);
        RequireOpen();
        State = RunState.NeedsAttention;
        (LastErrorCode, LastError) = (errorCode, error.Length <= LastErrorMaxLength ? error : error[..LastErrorMaxLength]);
        Supersede();
    }

    /// <summary>Marks the run done, in the save of the action it ran.</summary>
    public void Complete(DateTimeOffset now, Guid executionId)
    {
        RequireOpen();
        End(RunState.Done, now);
        ExecutionId = executionId;
        (LastError, LastErrorCode) = (null, null);
    }

    /// <summary>Links the run to the history row of the event that planned or moved it.</summary>
    internal void SetPlannedBy(HistoryEntry entry) => PlannedBy = entry;

    private void Set(ScheduledCall call)
    {
        (Action, InputVersion, Input, Group) = (call.Action, call.InputVersion, call.Input, call.Group);
        (Why, DueRule, LocalTime, TimeZone, OnPause) = (call.Why, call.DueRule, call.LocalTime, call.TimeZone, call.OnPause);
        DueAt = call.DueAt;
        ReadyAt = call.DueAt;
        State = RunState.Planned;
    }

    private void StartOver()
    {
        State = RunState.Planned;
        Failures = 0;
        (FirstStartedAt, PausedAt) = (null, null);
        (LastError, LastErrorCode) = (null, null);
        Supersede();
    }

    private void End(RunState state, DateTimeOffset now)
    {
        State = state;
        (OpenKey, PausedAt) = (null, null);
        CompletedAt = now;
        Supersede();
    }

    private void Supersede()
    {
        Attempts++;
        LeaseUntil = null;
    }

    private void Require(RunState state)
    {
        if (State != state)
        {
            throw new InvalidOperationException($"Run {Id} is {State} and not {state}.");
        }
    }

    private void RequireOpen()
    {
        if (!IsOpen)
        {
            throw new InvalidOperationException($"Run {Id} is {State}, so nothing about it can change.");
        }
    }
}
