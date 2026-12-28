namespace AppTemplate.Api.Data;

/// <summary>
/// One committed domain event, stored append-only in the same transaction as the aggregate change it describes.
/// Written only by the action pipeline; never updated or deleted. Read through the <c>get_history</c> query.
/// </summary>
public sealed class HistoryEntry
{
    public const int ReasonMaxLength = 500;
    public const int CauseKindMaxLength = 20;
    public const int CauseTextMaxLength = 200;

    // EF only.
    private HistoryEntry()
    {
        AggregateType = null!;
        AggregateId = null!;
        EventType = null!;
        Payload = null!;
        Action = null!;
        Channel = null!;
    }

    public HistoryEntry(
        string aggregateType,
        string aggregateId,
        int aggregateVersion,
        string eventType,
        int eventVersion,
        string payload,
        DateTimeOffset occurredAt,
        Guid executionId,
        string action,
        string channel,
        string? client,
        Guid? userId,
        string? reason,
        string? traceId,
        string? accessGroups,
        string? previousAccessGroups)
    {
        AggregateType = aggregateType;
        AggregateId = aggregateId;
        AggregateVersion = aggregateVersion;
        EventType = eventType;
        EventVersion = eventVersion;
        Payload = payload;
        OccurredAt = occurredAt;
        ExecutionId = executionId;
        Action = action;
        Channel = channel;
        Client = client;
        UserId = userId;
        Reason = reason;
        TraceId = traceId;
        AccessGroups = accessGroups;
        PreviousAccessGroups = previousAccessGroups;
    }

    /// <summary>Store-generated and monotonic: the global order of history. Agents cite it as evidence.</summary>
    public long Id { get; init; }

    /// <summary>CLR name of the owning aggregate root, e.g. <c>User</c>.</summary>
    public string AggregateType { get; init; }

    /// <summary>The owning root's key as the change set writes it (a lowercase GUID for Guid ids).</summary>
    public string AggregateId { get; init; }

    /// <summary>The owning root's <c>Version</c> after the execute that raised the event.</summary>
    public int AggregateVersion { get; init; }

    /// <summary>The event's stable <c>[Event]</c> name, e.g. <c>user.registered</c>.</summary>
    public string EventType { get; init; }

    public int EventVersion { get; init; }

    /// <summary>The event serialized as JSON with the API's serializer options.</summary>
    public string Payload { get; init; }

    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>Groups the rows written by one execute.</summary>
    public Guid ExecutionId { get; init; }

    /// <summary>The action that raised the event, e.g. <c>rename_project</c>.</summary>
    public string Action { get; init; }

    /// <summary><c>http</c>, <c>mcp</c> or <c>in_process</c>.</summary>
    public string Channel { get; init; }

    /// <summary>The MCP client name when known.</summary>
    public string? Client { get; init; }

    /// <summary>
    /// The user who made the change. Null for the system, and for rows from before users existed. Only the id, so
    /// history collects no names.
    /// </summary>
    public Guid? UserId { get; init; }

    /// <summary>The agent connection that made the change for <see cref="UserId"/>; null when no connected agent did.</summary>
    public Guid? AgentConnectionId { get; init; }

    /// <summary>Why the caller says it made the change. Caller-supplied, not a domain fact.</summary>
    public string? Reason { get; init; }

    /// <summary>Trace id of the execute span; null when no trace was recorded.</summary>
    public string? TraceId { get; init; }

    /// <summary>
    /// The root's access groups after the execute, as <c>AccessGroupList</c> writes them: sorted and separated by a space.
    /// Empty when the root has no group; null when its type has no access groups, or had none when the row was written.
    /// </summary>
    public string? AccessGroups { get; init; }

    /// <summary>The groups the root had before the execute, only when the execute changed them.</summary>
    public string? PreviousAccessGroups { get; init; }

    /// <summary>
    /// The chain this change belongs to: the <see cref="ExecutionId"/> of the execute that started it. Null on rows
    /// written before causes were recorded.
    /// </summary>
    public Guid? CorrelationId { get; init; }

    /// <summary>The <see cref="Id"/> of the history row that directly led to this change; null at the start of a chain.</summary>
    public long? CausationId { get; init; }

    /// <summary><c>request</c>, <c>event</c>, <c>schedule</c>, <c>job</c> or <c>external</c>; null when no cause was recorded.</summary>
    public string? CauseKind { get; init; }

    /// <summary>For <c>event</c> the subscriber key, for <c>schedule</c> the run's purpose, for <c>job</c> its name, for <c>external</c> the source.</summary>
    public string? CauseName { get; init; }

    /// <summary>For <c>schedule</c> the run's id, for <c>external</c> the sender's own reference, for <c>job</c> an optional run id.</summary>
    public string? CauseReference { get; init; }

    /// <summary>For <c>schedule</c> the date the run was planned for, which can be long before it ran; null for every other kind.</summary>
    public DateTimeOffset? CauseDueAt { get; init; }

    /// <summary>The process step the change belongs to, as JSON (<c>process</c>, <c>version</c>, <c>step</c>, <c>instance</c>).</summary>
    public string? Step { get; init; }
}
