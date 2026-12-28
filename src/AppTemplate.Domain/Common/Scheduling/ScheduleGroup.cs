using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Common.Scheduling;

/// <summary>
/// Planned runs that share a limit, declared once as a <c>static readonly</c> field. The limits are settings, so an
/// operator changes them without a deploy.
/// </summary>
/// <param name="Name">Matches <c>^[a-z0-9-]+$</c>. Stored with each run, so never rename it while runs are open.</param>
/// <param name="Label">The name people see.</param>
/// <param name="PerHour">The most runs that start in any 60 minutes. Its smallest value must be at least 1.</param>
/// <param name="PerDay">The most runs that start in any 24 hours, when there is such a limit.</param>
public sealed record ScheduleGroup(string Name, string Label, Setting<int> PerHour, Setting<int>? PerDay = null);
