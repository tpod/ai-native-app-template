using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Homes;

public readonly record struct TenancyId : IValueObject<TenancyId, Guid>
{
    private TenancyId(Guid value) => Value = value;

    public Guid Value { get; }

    public static TenancyId From(Guid value) => new(value);

    public static TenancyId FromTrusted(Guid value) => new(value);
}
