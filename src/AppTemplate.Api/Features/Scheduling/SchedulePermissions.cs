namespace AppTemplate.Api.Features.Scheduling;

internal static class SchedulePermissions
{
    /// <summary>For the planned runs of a record. The queries look at it too, to say what the caller may change.</summary>
    public const string Manage = "schedule.manage";

    /// <summary>For the scheduler itself, whatever record a run is about.</summary>
    public const string Control = "schedule.control";
}
