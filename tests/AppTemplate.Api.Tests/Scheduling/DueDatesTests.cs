using System.Net;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>A date that a pause moves keeps its time on the wall clock and respects the app's calendar.</summary>
public sealed class DueDatesTests : ScheduleTestBase
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    private readonly TestAdjuster _adjuster = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddSingleton<IDueDateAdjuster>(_adjuster);
    }

    [Theory]
    [InlineData("2027-04-05T02:17:00Z", "2027-04-05T08:00:00Z")] // 03:17 in London
    [InlineData("2027-04-05T08:00:00Z", "2027-04-05T08:00:00Z")] // exactly 09:00
    [InlineData("2027-04-05T08:00:01Z", "2027-04-06T08:00:00Z")]
    [InlineData("2027-03-27T10:00:00Z", "2027-03-28T08:00:00Z")] // the clocks go forward in between
    [InlineData("2027-10-30T09:00:00Z", "2027-10-31T09:00:00Z")] // and back
    [InlineData("2027-07-01T23:30:00Z", "2027-07-02T08:00:00Z")] // it is the next day in London already
    public void NextAt_NineInLondon_IsTheNextNineOnTheWallClock(string moment, string expected)
        => DueDates.NextAt(Parse(moment), new TimeOnly(9, 0), London).ShouldBe(Parse(expected));

    [Fact]
    public async Task Resume_RunWithALocalTime_KeepsTheTimeOfDay()
    {
        Factory.Time.SetUtcNow(Parse("2027-03-01T12:00:00Z"));
        var id = await CreateNote();
        await Plan(new { subjectId = id, due = "local", at = "2027-03-10T09:00:00Z", onPause = "move_date" });
        await Pause(id);
        Factory.Time.SetUtcNow(Parse("2027-03-25T15:30:00Z"));

        await Resume(id);

        // 8 days and 21 hours were left: 3 April at 13:30 in London, so the next 09:00 is a day later, in summer time.
        (await OnlyRun()).DueAt.ShouldBe(Parse("2027-04-04T08:00:00Z"));
    }

    [Fact]
    public async Task Resume_WithAdjuster_SkipsAHoliday()
    {
        var id = await PausedRun();
        _adjuster.Add = TimeSpan.FromDays(1);
        Factory.Time.Advance(TimeSpan.FromDays(5));

        await Resume(id);

        (await OnlyRun()).DueAt.ShouldBe(Now.AddDays(2));
        _adjuster.Purposes.ShouldNotBeEmpty();
        _adjuster.Purposes.ShouldAllBe(p => p == "stamp");
    }

    [Fact]
    public async Task Resume_AdjusterGoesBack_FailsAndStaysPaused()
    {
        var id = await PausedRun();
        _adjuster.Add = TimeSpan.FromSeconds(-1);

        (await Preview("resume_schedule", new { subjectType = "Note", subjectId = id }))
            .ShouldFailWith("internal.unexpected", HttpStatusCode.InternalServerError);

        (await OnlyRun()).State.ShouldBe(RunState.Paused);
    }

    [Fact]
    public async Task Resume_OverdueRun_IsNotAdjusted()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, onPause = "move_date" });
        var date = (await OnlyRun()).DueAt;
        Factory.Time.Advance(TimeSpan.FromDays(2));
        await Pause(id);
        _adjuster.Add = TimeSpan.FromDays(1);

        await Resume(id);

        (await OnlyRun()).DueAt.ShouldBe(date);
        _adjuster.Purposes.ShouldBeEmpty();
    }

    /// <summary>A note whose run has a day left when it is paused.</summary>
    private async Task<string> PausedRun()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, onPause = "move_date" });
        await Pause(id);
        return id;
    }

    private async Task Pause(string id) => (await PreviewAndExecute("pause_schedule", new { subjectType = "Note", subjectId = id })).execute.ShouldSucceed();

    private async Task Resume(string id) => (await PreviewAndExecute("resume_schedule", new { subjectType = "Note", subjectId = id })).execute.ShouldSucceed();

    private static DateTimeOffset Parse(string moment) => DateTimeOffset.Parse(moment, System.Globalization.CultureInfo.InvariantCulture);

    private sealed class TestAdjuster : IDueDateAdjuster
    {
        public TimeSpan Add { get; set; }

        public List<string> Purposes { get; } = [];

        public DateTimeOffset Adjust(string purpose, DateTimeOffset due, TimeZoneInfo zone)
        {
            Purposes.Add(purpose);
            return due + Add;
        }
    }
}
