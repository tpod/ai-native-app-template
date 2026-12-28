using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Scheduling;

/// <summary>No run of the group starts any more. Dates do not move.</summary>
[Event("schedule_group.stopped", 1)]
public sealed record ScheduleGroupStopped(Guid StateId, string Name) : IDomainEvent;

/// <summary>Runs of the group start again, within its limit.</summary>
[Event("schedule_group.released", 1)]
public sealed record ScheduleGroupReleased(Guid StateId, string Name) : IDomainEvent;
