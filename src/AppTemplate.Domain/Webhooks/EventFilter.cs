using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Webhooks;

/// <summary>
/// Which events a webhook receives: <c>*</c> for all, or a set of <c>[Event]</c> names. Webhook lifecycle events are
/// never matched, not even by <c>*</c>: their payloads hold other receivers' URLs, which often carry tokens.
/// </summary>
public sealed record EventFilter : IValueObject<EventFilter, string>
{
    public const string All = "*";
    public const string ReservedPrefix = "webhook_subscription.";

    private EventFilter(string value) => Value = value;

    /// <summary><see cref="All"/>, or the distinct names in ordinal order joined with commas.</summary>
    public string Value { get; }

    public IReadOnlyList<string> Names => Value.Split(',');

    /// <param name="names">The names to match, or <see cref="All"/> alone.</param>
    /// <param name="known">Every event name a webhook can receive.</param>
    public static OneOf<EventFilter, ValidationError> Create(IReadOnlyList<string>? names, IReadOnlySet<string> known)
    {
        if (names is null || names.Count == 0)
        {
            return new ValidationError(
                "event_filter.empty",
                "No events are listed.",
                $"List at least one event name, or \"{All}\" for every event. {Available(known)}");
        }

        var distinct = names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (distinct.Contains(All))
        {
            return distinct.Count == 1
                ? new EventFilter(All)
                : new ValidationError(
                    "event_filter.mixed",
                    $"\"{All}\" is combined with other event names.",
                    $"Use \"{All}\" alone, or list only event names.");
        }

        // JSON arrays may hold null elements, which nullable annotations do not stop.
        var unknown = distinct.FindIndex(n => n is null || !known.Contains(n) || IsReserved(n));
        return unknown < 0
            ? new EventFilter(string.Join(',', distinct))
            : new ValidationError(
                "event_filter.unknown_event",
                $"No event named '{distinct[unknown]}' can be delivered to a webhook.",
                Available(known));
    }

    public static EventFilter FromTrusted(string value) => new(value);

    public static bool IsReserved(string eventName) => eventName.StartsWith(ReservedPrefix, StringComparison.Ordinal);

    public bool Matches(string eventName)
        => !IsReserved(eventName) && (Value == All || Names.Contains(eventName, StringComparer.Ordinal));

    private static string Available(IReadOnlySet<string> known)
        => $"Known events: {string.Join(", ", known.Where(n => !IsReserved(n)).Order(StringComparer.Ordinal))}.";
}
