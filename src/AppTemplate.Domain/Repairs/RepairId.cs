using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Repairs;

public readonly record struct RepairId : IValueObject<RepairId, Guid>
{
    private RepairId(Guid value) => Value = value;

    public Guid Value { get; }

    public static RepairId From(Guid value) => new(value);

    public static RepairId FromTrusted(Guid value) => new(value);
}
