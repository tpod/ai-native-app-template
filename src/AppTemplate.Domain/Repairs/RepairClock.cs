using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Repairs;

/// <summary>The moment something happens to a repair, and the calendar its deadlines follow.</summary>
/// <param name="Zone">The time zone the homes are in.</param>
public sealed record RepairClock(DateTimeOffset Now, TimeZoneInfo Zone)
{
    public DateOnly Today => DayOf(Now);

    public DateOnly DayOf(DateTimeOffset moment) => CalendarDays.Today(moment, Zone);

    /// <summary>What a clock on the wall shows in the homes.</summary>
    public TimeOnly TimeOf(DateTimeOffset moment) => TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, Zone).DateTime);

    /// <summary>The moment a day is over: midnight at the start of the next one.</summary>
    public DateTimeOffset EndOf(DateOnly day) => CalendarDays.StartOf(day.AddDays(1), Zone);
}
