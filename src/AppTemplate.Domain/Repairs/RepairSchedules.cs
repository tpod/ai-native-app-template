using AppTemplate.Domain.Common.Scheduling;

namespace AppTemplate.Domain.Repairs;

/// <summary>What happens to a repair by itself at a later time.</summary>
public static class RepairSchedules
{
    public static readonly ScheduleGroup Closing = new("repair-closing", "Closing finished repairs", RepairSettings.ClosingsPerHour);
}
