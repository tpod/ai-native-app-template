namespace AppTemplate.Api.DemoData;

/// <summary>
/// Records that make an empty development database worth looking at. Implement it in a feature folder; it is found by
/// itself, and exists only in Development.
/// </summary>
public interface IDemoData
{
    /// <summary>
    /// What happens, in order of time. The list must be the same on every run, apart from the moments, which follow
    /// <paramref name="clock"/>. Add new steps at the end: a run skips everything before the last step it did earlier.
    /// </summary>
    IReadOnlyList<DemoStep> Steps(DemoClock clock);
}

/// <summary>One action of the demo data.</summary>
/// <param name="Key">Names the step in history, once over all demo data, and never changes. The input of a later step finds the record by it.</param>
/// <param name="At">When it happens. Not in the future.</param>
/// <param name="Input">The action's input, given the ids of the records that earlier steps made.</param>
/// <param name="Makes">The aggregate type whose id later steps need, as history names it, or null when they need none.</param>
public sealed record DemoStep(string Key, DateTimeOffset At, string Action, Func<DemoIds, object> Input, string? Makes = null);

/// <summary>The ids of the records that the steps made, by the key of the step.</summary>
public sealed class DemoIds
{
    private readonly Dictionary<string, Guid> _ids = new(StringComparer.Ordinal);

    public Guid this[string key]
    {
        get => _ids.TryGetValue(key, out var id) ? id : throw new InvalidOperationException($"No earlier step '{key}' made a record.");
        internal set => _ids[key] = value;
    }
}

/// <summary>Moments around now, on the clock of the place the app is about.</summary>
public sealed class DemoClock(DateTimeOffset now, TimeZoneInfo zone)
{
    public DateTimeOffset Now => now;

    /// <summary>The day it is <paramref name="days"/> after today; negative for before.</summary>
    public DateOnly Day(int days) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime).AddDays(days);

    /// <summary>That day at an hour that exists on every day: use office hours.</summary>
    public DateTimeOffset At(int days, int hour, int minute = 0)
    {
        var local = Day(days).ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
