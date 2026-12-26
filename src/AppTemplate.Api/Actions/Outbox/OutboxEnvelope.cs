using System.Text.Json;

namespace AppTemplate.Api.Actions.Outbox;

/// <summary>
/// One committed event as external subscribers see it (publishers and webhooks). <see cref="Data"/> is the
/// payload exactly as history stored it, never re-serialized from a CLR type, so an event version bump does not
/// break pending deliveries.
/// </summary>
/// <param name="Id">The delivery id: stable across retries of this event to this subscriber; dedupe on it.</param>
/// <param name="EventId">The event's history row id, the same for every subscriber; a later event's <paramref name="CausationId"/> points to it.</param>
/// <param name="CorrelationId">The chain of changes the event belongs to; null for an event from before causes were recorded.</param>
/// <param name="CausationId">The <paramref name="EventId"/> of the event that caused this one; null at the start of a chain.</param>
public sealed record OutboxEnvelope(
    long Id,
    string Event,
    int EventVersion,
    string AggregateType,
    string AggregateId,
    int AggregateVersion,
    DateTimeOffset OccurredAt,
    string? TraceId,
    JsonElement Data,
    long EventId,
    Guid? CorrelationId,
    long? CausationId);
