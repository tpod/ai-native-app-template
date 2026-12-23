using AppTemplate.Api.Settings;
using Shouldly;

namespace AppTemplate.Api.Tests.Settings;

public sealed class SettingDatesTests
{
    private static readonly TimeZoneInfo Stockholm = TimeZoneInfo.FindSystemTimeZoneById("Europe/Stockholm");

    [Fact]
    public void Today_2330UtcInStockholm_IsNextDay()
        => SettingDates.Today(new DateTimeOffset(2026, 3, 9, 23, 30, 0, TimeSpan.Zero), Stockholm).ShouldBe(new DateOnly(2026, 3, 10));

    [Fact]
    public void StartOf_SummerDayInStockholm_IsPreviousDay2200Utc()
        => SettingDates.StartOf(new DateOnly(2026, 7, 1), Stockholm).ShouldBe(new DateTimeOffset(2026, 6, 30, 22, 0, 0, TimeSpan.Zero));

    [Fact]
    public void StartOf_WinterDayInStockholm_IsPreviousDay2300Utc()
        => SettingDates.StartOf(new DateOnly(2026, 1, 15), Stockholm).ShouldBe(new DateTimeOffset(2026, 1, 14, 23, 0, 0, TimeSpan.Zero));
}
