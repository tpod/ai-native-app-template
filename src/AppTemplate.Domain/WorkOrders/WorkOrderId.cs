using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.WorkOrders;

public readonly record struct WorkOrderId : IValueObject<WorkOrderId, Guid>
{
    private WorkOrderId(Guid value) => Value = value;

    public Guid Value { get; }

    public static WorkOrderId From(Guid value) => new(value);

    public static WorkOrderId FromTrusted(Guid value) => new(value);
}
