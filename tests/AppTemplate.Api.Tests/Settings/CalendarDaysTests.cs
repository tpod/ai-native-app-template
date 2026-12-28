using AppTemplate.Domain.Common;
using Shouldly;

namespace AppTemplate.Api.Tests.Settings;

public sealed class CalendarDaysTests
{
    private static readonly TimeZoneInfo Stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void Today_2330UtcInStockholm_IsNextDay()
        => CalendarDays.Today(new DateTimeOffset(2026, 3, 9, 23, 30, 0, TimeSpan.Zero), Stockholm).ShouldBe(new DateOnly(2026, 3, 10));

    [Fact]
    public void StartOf_SummerDayInStockholm_IsPreviousDay2200Utc()
        => CalendarDays.StartOf(new DateOnly(2026, 7, 1), Stockholm).ShouldBe(new DateTimeOffset(2026, 6, 30, 22, 0, 0, TimeSpan.Zero));

    [Fact]
    public void StartOf_MidnightRepeatsInAzores_IsFirstMidnight()
    {
        // On 31 October 2027 the Azores fall back from UTC+0 to UTC-1 at 01:00, so 00:00 to 01:00 happens twice.
        var azores = TimeZoneInfo.FindSystemTimeZoneById("Atlantic/Azores");

        CalendarDays.StartOf(new DateOnly(2027, 10, 31), azores).ShouldBe(new DateTimeOffset(2027, 10, 31, 0, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void StartOf_WinterDayInStockholm_IsPreviousDay2300Utc()
        => CalendarDays.StartOf(new DateOnly(2026, 1, 15), Stockholm).ShouldBe(new DateTimeOffset(2026, 1, 14, 23, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData("2027-03-28", "2027-03-28T01:30:00Z")] // skipped: 01:30 GMT becomes 02:30 BST
    [InlineData("2027-10-31", "2027-10-31T00:30:00Z")] // repeated: the first one, in BST
    [InlineData("2027-07-01", "2027-07-01T00:30:00Z")]
    [InlineData("2027-01-15", "2027-01-15T01:30:00Z")]
    public void MomentOf_HalfPastOneInLondon_HandlesSkippedAndRepeatedTimes(string day, string expected)
        => CalendarDays.MomentOf(
                DateOnly.Parse(day, System.Globalization.CultureInfo.InvariantCulture), new TimeOnly(1, 30), TimeZoneInfo.FindSystemTimeZoneById("Europe/London"))
            .ShouldBe(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
}
