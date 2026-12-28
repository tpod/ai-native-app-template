namespace AppTemplate.Api.Features.Scheduling;

/// <summary>The permission that both the actions on planned runs and <c>list_scheduled_runs</c> look at.</summary>
internal static class SchedulePermissions
{
    public const string Manage = "schedule.manage";
}
