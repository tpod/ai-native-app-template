using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Homes;

public readonly record struct HomeId : IValueObject<HomeId, Guid>
{
    private HomeId(Guid value) => Value = value;

    public Guid Value { get; }

    public static HomeId From(Guid value) => new(value);

    public static HomeId FromTrusted(Guid value) => new(value);
}
