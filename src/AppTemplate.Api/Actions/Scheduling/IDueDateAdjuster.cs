namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// Optional: where the app keeps a date the framework calculates away from a holiday or a night. It is asked when a pause
/// moves a date, not for a date that an action or a person chose. Register at most one, as a singleton.
/// </summary>
public interface IDueDateAdjuster
{
    /// <summary>The moment to use instead of <paramref name="due"/>: the same one or a later one.</summary>
    /// <param name="purpose">What the run is for.</param>
    /// <param name="zone">The zone of the run's wall-clock time, or the app's own.</param>
    DateTimeOffset Adjust(string purpose, DateTimeOffset due, TimeZoneInfo zone);
}
