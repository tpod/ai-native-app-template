using System.Text.Json.Nodes;

namespace AppTemplate.Api.Actions.Preview;

/// <param name="Op">One of <c>added</c>, <c>modified</c>, <c>deleted</c>.</param>
public sealed record Change(string Entity, string Id, string Op, string Field, JsonNode? Before, JsonNode? After);

/// <param name="Event">The event's CLR type name, e.g. <c>NoteCreated</c>.</param>
/// <param name="EventType">The stable <c>[Event]</c> name, as <c>get_history</c> shows it, e.g. <c>note.created</c>.</param>
/// <param name="Subscribers">
/// Keys of the outbox subscribers registered for the event at preview time. Informational: the preview token does not
/// bind them, and the execute delivers to whoever is subscribed when it commits.
/// </param>
public sealed record SideEffect(string Event, string EventType, JsonNode Payload, IReadOnlyList<string> Subscribers);
