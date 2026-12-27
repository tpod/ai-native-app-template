namespace AppTemplate.Domain.Repairs;

/// <summary>Working days in England: not a weekend, and not a bank holiday of England and Wales.</summary>
/// <remarks>
/// The regular bank holidays are calculated, so there is no table that runs out. Now and then the government moves one or
/// adds one; those are in <see cref="Moved"/> and <see cref="Added"/>, from https://www.gov.uk/bank-holidays. Look there
/// when a change is announced.
/// </remarks>
public static class WorkingDays
{
    private static readonly Dictionary<DateOnly, DateOnly> Moved = new()
    {
        // The spring bank holiday of 2022, for the Platinum Jubilee.
        [new(2022, 5, 30)] = new(2022, 6, 2),
    };

    private static readonly HashSet<DateOnly> Added =
    [
        // The Platinum Jubilee, the state funeral of Queen Elizabeth II and the coronation of King Charles III.
        new(2022, 6, 3),
        new(2022, 9, 19),
        new(2023, 5, 8),
    ];

    /// <summary>The last day of a period of working days. The day it is counted from is not part of it.</summary>
    public static DateOnly Add(DateOnly from, int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);
        var day = from;
        for (var left = days; left > 0;)
        {
            day = day.AddDays(1);
            if (IsWorkingDay(day))
            {
                left--;
            }
        }

        return day;
    }

    public static bool IsWorkingDay(DateOnly day)
        => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !BankHolidays(day.Year).Contains(day);

    /// <summary>The bank holidays of a year in England and Wales, in order.</summary>
    public static IReadOnlyList<DateOnly> BankHolidays(int year)
    {
        var easter = EasterSunday(year);
        var christmas = new DateOnly(year, 12, 25);
        var boxingDay = new DateOnly(year, 12, 26);
        DateOnly[] regular =
        [
            NextMondayIfWeekend(new(year, 1, 1)),
            easter.AddDays(-2),
            easter.AddDays(1),
            FirstMonday(year, 5),
            LastMonday(year, 5),
            LastMonday(year, 8),

            // Each gets a day of its own: a Christmas at the weekend moves past Boxing Day, never onto it.
            christmas.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? new(year, 12, 27) : christmas,
            boxingDay.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? new(year, 12, 28) : boxingDay,
        ];
        return [.. regular.Select(day => Moved.GetValueOrDefault(day, day)).Concat(Added.Where(day => day.Year == year)).Order()];
    }

    private static DateOnly NextMondayIfWeekend(DateOnly day) => day.DayOfWeek switch
    {
        DayOfWeek.Saturday => day.AddDays(2),
        DayOfWeek.Sunday => day.AddDays(1),
        _ => day,
    };

    private static DateOnly FirstMonday(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return first.AddDays(((int)DayOfWeek.Monday - (int)first.DayOfWeek + 7) % 7);
    }

    private static DateOnly LastMonday(int year, int month)
    {
        var last = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        return last.AddDays(-(((int)last.DayOfWeek - (int)DayOfWeek.Monday + 7) % 7));
    }

    /// <summary>Easter Sunday of the Gregorian calendar, by the method of Meeus, Jones and Butcher.</summary>
    private static DateOnly EasterSunday(int year)
    {
        var (century, yearOfCentury) = Math.DivRem(year, 100);
        var golden = year % 19;
        var correction = (century + 8) / 25;
        var moon = ((19 * golden) + century - (century / 4) - ((century - correction + 1) / 3) + 15) % 30;
        var weekday = (32 + (2 * (century % 4)) + (2 * (yearOfCentury / 4)) - moon - (yearOfCentury % 4)) % 7;
        var late = (golden + (11 * moon) + (22 * weekday)) / 451;
        var (month, day) = Math.DivRem(moon + weekday - (7 * late) + 114, 31);
        return new DateOnly(year, month, day + 1);
    }
}
