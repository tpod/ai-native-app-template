using System.Globalization;
using AppTemplate.Domain.Repairs;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

public sealed class WorkingDaysTests
{
    // The published days: https://www.gov.uk/bank-holidays, read on 2026-12-27.
    [Theory]
    [InlineData(2021, "01-01 04-02 04-05 05-03 05-31 08-30 12-27 12-28")]
    [InlineData(2022, "01-03 04-15 04-18 05-02 06-02 06-03 08-29 09-19 12-26 12-27")]
    [InlineData(2023, "01-02 04-07 04-10 05-01 05-08 05-29 08-28 12-25 12-26")]
    [InlineData(2024, "01-01 03-29 04-01 05-06 05-27 08-26 12-25 12-26")]
    [InlineData(2025, "01-01 04-18 04-21 05-05 05-26 08-25 12-25 12-26")]
    [InlineData(2026, "01-01 04-03 04-06 05-04 05-25 08-31 12-25 12-28")]
    [InlineData(2027, "01-01 03-26 03-29 05-03 05-31 08-30 12-27 12-28")]
    [InlineData(2028, "01-03 04-14 04-17 05-01 05-29 08-28 12-25 12-26")]
    [InlineData(2029, "01-01 03-30 04-02 05-07 05-28 08-27 12-25 12-26")]
    public void BankHolidays_PublishedYear_AreThePublishedDays(int year, string days)
        => string.Join(' ', WorkingDays.BankHolidays(year).Select(d => d.ToString("MM-dd", CultureInfo.InvariantCulture))).ShouldBe(days);

    [Theory]
    [InlineData("2026-01-05", 5, "2026-01-12")]
    [InlineData("2026-01-02", 1, "2026-01-05")] // over a weekend
    [InlineData("2026-01-03", 1, "2026-01-05")] // from a Saturday
    [InlineData("2026-04-02", 1, "2026-04-07")] // over Easter
    [InlineData("2026-12-24", 3, "2026-12-31")] // over Christmas, with Boxing Day moved to the Monday
    [InlineData("2026-12-31", 1, "2027-01-04")] // into the next year
    [InlineData("2026-01-05", 0, "2026-01-05")]
    public void Add_FromDay_SkipsDaysNobodyWorks(string from, int days, string last)
        => WorkingDays.Add(Day(from), days).ShouldBe(Day(last));

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
