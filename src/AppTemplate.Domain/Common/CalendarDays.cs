namespace AppTemplate.Domain.Common;

/// <summary>Calendar days in a time zone, usually the app's own: <c>Settings:TimeZone</c>.</summary>
public static class CalendarDays
{
    /// <summary>Midnight at the start of <paramref name="day"/> in <paramref name="zone"/>, as an absolute moment.</summary>
    public static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        // Where midnight does not exist (a clock jumps over it), the day starts at the first moment after the jump.
        while (zone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        // Where midnight happens twice (a clock falls back over it), the day starts at the first one: the larger offset.
        var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }

    /// <summary>
    /// A time of day on <paramref name="day"/> in <paramref name="zone"/>, as an absolute moment. A time that the clock
    /// jumps over moves forward by the length of the jump; a time that happens twice means the first one.
    /// </summary>
    public static DateTimeOffset MomentOf(DateOnly day, TimeOnly time, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        if (!zone.IsInvalidTime(local))
        {
            var offset = zone.IsAmbiguousTime(local) ? zone.GetAmbiguousTimeOffsets(local).Max() : zone.GetUtcOffset(local);
            return new DateTimeOffset(local, offset).ToUniversalTime();
        }

        // Read with the offset from before the jump, the time lands as far after the jump as it was into it.
        var before = local;
        while (zone.IsInvalidTime(before))
        {
            before = before.AddMinutes(-1);
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(before)).ToUniversalTime();
    }

    /// <summary>The calendar day it is in <paramref name="zone"/> at <paramref name="now"/>.</summary>
    public static DateOnly Today(DateTimeOffset now, TimeZoneInfo zone)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
}
