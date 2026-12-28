using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>The date a run gets when the framework, and not an action or a person, moves it.</summary>
internal static class DueDates
{
    /// <summary>The next time it is <paramref name="time"/> in <paramref name="zone"/>, at or after <paramref name="moment"/>.</summary>
    public static DateTimeOffset NextAt(DateTimeOffset moment, TimeOnly time, TimeZoneInfo zone)
    {
        var day = CalendarDays.Today(moment, zone);
        var today = CalendarDays.MomentOf(day, time, zone);
        return today >= moment ? today : CalendarDays.MomentOf(day.AddDays(1), time, zone);
    }

    /// <summary>
    /// The date of a paused run after a resume now, or null when it stays: the time that was left, then the run's time on
    /// the wall clock, then the app's own calendar.
    /// </summary>
    /// <exception cref="InvalidOperationException">The app's adjuster went back in time.</exception>
    public static DateTimeOffset? AfterPause(ScheduledRun run, DateTimeOffset now, TimeZoneInfo appZone, IDueDateAdjuster? adjuster)
    {
        if (run.MovedDate(now) is not { } moved)
        {
            return null;
        }

        var zone = run.TimeZone is { } own ? TimeZoneInfo.FindSystemTimeZoneById(own) : appZone;
        var due = run.LocalTime is { } time ? NextAt(moved, time, zone) : moved;
        if (adjuster is null)
        {
            return due;
        }

        var adjusted = adjuster.Adjust(run.Purpose, due, zone);
        return adjusted >= due
            ? adjusted.ToUniversalTime()
            : throw new InvalidOperationException($"{adjuster.GetType().Name} moved the date of '{run.Purpose}' back from {due:u} to {adjusted:u}; it may only move a date forward.");
    }
}
