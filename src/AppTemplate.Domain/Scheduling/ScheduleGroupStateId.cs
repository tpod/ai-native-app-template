using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Scheduling;

public readonly record struct ScheduleGroupStateId : IValueObject<ScheduleGroupStateId, Guid>
{
    private ScheduleGroupStateId(Guid value) => Value = value;

    public Guid Value { get; }

    public static ScheduleGroupStateId From(Guid value) => new(value);

    public static ScheduleGroupStateId FromTrusted(Guid value) => new(value);
}
