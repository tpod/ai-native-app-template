namespace AppTemplate.Api.Features.History;

/// <param name="Status">Where the whole chain stands, the same on every page. Null when the caller may see nothing of the chain.</param>
/// <param name="Changes">A page of the chain's changes, oldest first. Empty when the caller may see nothing of the chain.</param>
public sealed record ChainDto(ChainStatusDto? Status, IReadOnlyList<ChainChangeDto> Changes);

/// <summary>The first of these that applies, from the top.</summary>
public enum ChainState
{
    /// <summary>A planned run waits for a person's decision, or a handler gave up. The latter stays so: nothing runs it again.</summary>
    NeedsAttention,

    /// <summary>A handler has not finished, or is tried again.</summary>
    Working,

    /// <summary>A run is planned.</summary>
    Waiting,

    /// <summary>Every open run is paused.</summary>
    Paused,

    /// <summary>Nothing more follows in this chain.</summary>
    Finished,
}

/// <param name="OpenSteps">How many steps are not over: working, retrying, planned, paused or in need of attention. Hidden ones count.</param>
/// <param name="NextAction">The action that comes first, or that needs attention. Null for a handler, and when the caller may not see it.</param>
/// <param name="NextAt">When something happens next, if that is known and the caller may see it. A date in the past means it is late.</param>
/// <param name="Changes">How many changes the chain holds, hidden ones included.</param>
/// <param name="HiddenChanges">How many of them the caller may not see.</param>
/// <param name="Records">How many records those changed that the caller may see.</param>
public sealed record ChainStatusDto(
    ChainState State, int OpenSteps, string? NextAction, DateTimeOffset? NextAt,
    int Changes, int HiddenChanges, int Records, DateTimeOffset StartedAt, DateTimeOffset LastChangeAt);

/// <summary>One change in a chain: everything that one execute did.</summary>
/// <param name="Id">The lowest id of its entries. Pass the last one of a page as <c>afterId</c> for the next.</param>
/// <param name="CausedBy">The <c>executionId</c> of the change that led to this one; null at the start of the chain.</param>
/// <param name="Hidden">True when the caller may see none of its records: only its ids and time are given.</param>
/// <param name="HiddenEntries">How many of its entries are about records the caller may not see.</param>
/// <param name="Entries">What it did, one entry per event, in order.</param>
/// <param name="Steps">What it set off that is not a change: a handler that has not finished, or a planned run.</param>
public sealed record ChainChangeDto(
    long Id, Guid ExecutionId, Guid? CausedBy, DateTimeOffset OccurredAt, bool Hidden, int HiddenEntries,
    IReadOnlyList<ChainEntryDto> Entries, IReadOnlyList<ChainStepDto> Steps);

public enum ChainStepKind
{
    /// <summary>An event handler of the app that answers the change.</summary>
    Handler,

    /// <summary>An action planned for a later time.</summary>
    Run,
}

public enum ChainStepState
{
    /// <summary>The handler has not finished.</summary>
    Working,

    /// <summary>The handler failed and is tried again.</summary>
    Retrying,

    /// <summary>The handler failed too often and is not tried again.</summary>
    GaveUp,

    /// <summary>The run waits for its date, or is tried again.</summary>
    Planned,

    /// <summary>The run waits until its record is resumed.</summary>
    Paused,

    /// <summary>The run did not succeed. A person has to retry, move or cancel it.</summary>
    NeedsAttention,

    /// <summary>The run was cancelled. <see cref="ChainStepDto.EndedBy"/> is the change that did it.</summary>
    CalledOff,

    /// <summary>The run got another date in another chain, <see cref="ChainStepDto.EndedBy"/>, and continues there.</summary>
    Moved,

    /// <summary>The run was done and had nothing to change.</summary>
    Done,
}

/// <summary>
/// Something a change set off that is not a change itself, or not yet. A handler or a run that made a change is not a
/// step: that change is in the chain.
/// </summary>
/// <param name="Hidden">True when the caller may not see the change. Only the kind and the state are given then.</param>
/// <param name="Name">The name of the handler, or the purpose of the run.</param>
/// <param name="Action">The action a run will do.</param>
/// <param name="DueAt">The date of a run. Null for one that was moved or called off when its date counted from the save.</param>
/// <param name="DueRule">Where that date comes from, in words.</param>
/// <param name="NextAttemptAt">When it is tried again after a failure.</param>
/// <param name="Why">Why the run is planned. Only for a caller with <c>schedule.read</c>.</param>
/// <param name="ErrorCode">Why a run last did not succeed.</param>
/// <param name="Error">The same in words. Only for a caller with <c>schedule.read</c>, or <c>outbox.read</c> for a handler.</param>
/// <param name="EndedBy">For a run that was moved or called off, the change that did it.</param>
public sealed record ChainStepDto(
    ChainStepKind Kind, ChainStepState State, bool Hidden, string? Name, string? Action, Guid? RunId, DateTimeOffset? DueAt, string? DueRule,
    DateTimeOffset? NextAttemptAt, string? Why, string? ErrorCode, string? Error, ChainStepEndDto? EndedBy);

/// <summary>The change that moved a run or called it off. Often it is in another chain, the one it started.</summary>
/// <param name="CorrelationId">Its chain, for <c>get_history_chain</c>.</param>
/// <param name="UserId">Who made it. Null for the system.</param>
/// <param name="AgentName">The agent that made it for that user, if one did.</param>
public sealed record ChainStepEndDto(Guid CorrelationId, Guid ExecutionId, DateTimeOffset OccurredAt, Guid? UserId, string? UserName, string? AgentName);

/// <param name="RecordName">What people call the record now, when its type names its records.</param>
/// <param name="Change">The same entry as <c>get_history</c> returns.</param>
public sealed record ChainEntryDto(string AggregateType, string AggregateId, string? RecordName, HistoryEntryDto Change);
