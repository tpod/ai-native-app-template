using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Scheduling;

/// <summary>
/// Whether a schedule group is stopped. The group itself is declared in code; this exists once it was stopped for the
/// first time, so a group without one runs.
/// </summary>
[ReadPermission("schedule.read")]
public sealed class ScheduleGroupState : AggregateRoot<ScheduleGroupStateId>
{
    // EF only.
    private ScheduleGroupState() => Name = null!;

    private ScheduleGroupState(ScheduleGroupStateId id, string name)
    {
        Id = id;
        Name = name;
    }

    /// <summary>The name of the group, as declared.</summary>
    public string Name { get; private set; }

    public bool Stopped { get; private set; }

    /// <summary>Since when it is stopped; null when it runs.</summary>
    [WhenSaved]
    public DateTimeOffset? StoppedAt { get; private set; }

    /// <summary>The state of a group that was never stopped.</summary>
    public static ScheduleGroupState Running(ScheduleGroupStateId id, string name) => new(id, name);

    /// <summary>Changes nothing when it is stopped already.</summary>
    public void Stop(DateTimeOffset now)
    {
        if (!Stopped)
        {
            (Stopped, StoppedAt) = (true, now);
            Raise(new ScheduleGroupStopped(Id.Value, Name));
        }
    }

    /// <summary>Changes nothing when it runs already.</summary>
    public void Release()
    {
        if (Stopped)
        {
            (Stopped, StoppedAt) = (false, null);
            Raise(new ScheduleGroupReleased(Id.Value, Name));
        }
    }
}
