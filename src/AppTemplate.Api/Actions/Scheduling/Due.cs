using System.Globalization;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// When a planned run is due. A preview and its execute run at different moments, so a date that comes from the clock
/// must say so (<see cref="After"/>, <see cref="WhenSaved"/>); given to <see cref="At"/>, it makes every execute stale.
/// </summary>
public sealed record Due
{
    private Due()
    {
    }

    /// <summary>The preview shows "when saved" instead of a moment.</summary>
    internal bool FollowsClock { get; private init; }

    private DateTimeOffset? Moment { get; init; }

    private TimeSpan? Period { get; init; }

    private (DateOnly Day, TimeOnly Time, string? Zone)? Wall { get; init; }

    private string? Rule { get; init; }

    /// <summary>A fixed moment, such as the end of a day.</summary>
    /// <param name="rule">Where it comes from, in words that every caller of the planning action may read.</param>
    public static Due At(DateTimeOffset moment, string rule) => new() { Moment = moment, Rule = CheckRule(rule) };

    /// <summary>This long after the save.</summary>
    public static Due After(TimeSpan period)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(period, TimeSpan.Zero);
        return new() { Period = period, Rule = $"{Words(period)} after saving", FollowsClock = true };
    }

    /// <summary>A moment that was calculated from the clock, such as a deadline that the domain set in this call.</summary>
    /// <param name="rule">Where it comes from, in words that every caller of the planning action may read.</param>
    public static Due WhenSaved(DateTimeOffset moment, string rule) => new() { Moment = moment, Rule = CheckRule(rule), FollowsClock = true };

    /// <summary>
    /// A time on the wall clock. A time that daylight saving skips moves forward by the gap; one that happens twice
    /// means the first.
    /// </summary>
    /// <param name="zone">An IANA time zone; null means the app's own, <c>Settings:TimeZone</c>.</param>
    public static Due Local(DateOnly day, TimeOnly time, string? zone = null) => new() { Wall = (day, time, zone) };

    /// <summary>The exact moment, the rule, and the wall-clock time and zone when the date was given as one.</summary>
    internal (DateTimeOffset At, string Rule, TimeOnly? LocalTime, string? Zone) Resolve(DateTimeOffset now, string appZone)
    {
        if (Wall is { } wall)
        {
            var zone = wall.Zone ?? appZone;
            return (
                CalendarDays.MomentOf(wall.Day, wall.Time, TimeZoneInfo.FindSystemTimeZoneById(zone)),
                string.Create(CultureInfo.InvariantCulture, $"{wall.Day:yyyy-MM-dd} at {wall.Time:HH:mm}, {zone}"),
                wall.Time,
                zone);
        }

        return ((Moment ?? now + Period!.Value).ToUniversalTime(), Rule!, null, null);
    }

    private static string CheckRule(string rule)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        return rule;
    }

    /// <summary>Whole days from two days on, so "24 hours" stays what people say for one day.</summary>
    private static string Words(TimeSpan period) => period switch
    {
        { Ticks: 0 } => "right",
        { TotalDays: >= 2 } when period.Ticks % TimeSpan.TicksPerDay == 0 => Count(period.Ticks / TimeSpan.TicksPerDay, "day"),
        _ when period.Ticks % TimeSpan.TicksPerHour == 0 => Count(period.Ticks / TimeSpan.TicksPerHour, "hour"),
        _ when period.Ticks % TimeSpan.TicksPerMinute == 0 => Count(period.Ticks / TimeSpan.TicksPerMinute, "minute"),
        _ => Count((long)Math.Ceiling(period.TotalSeconds), "second"),
    };

    private static string Count(long number, string unit)
        => string.Create(CultureInfo.InvariantCulture, $"{number} {unit}{(number == 1 ? "" : "s")}");
}
