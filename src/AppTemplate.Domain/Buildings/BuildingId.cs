using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Buildings;

public readonly record struct BuildingId : IValueObject<BuildingId, Guid>
{
    private BuildingId(Guid value) => Value = value;

    public Guid Value { get; }

    public static BuildingId From(Guid value) => new(value);

    public static BuildingId FromTrusted(Guid value) => new(value);

    /// <summary>The group of the building's officers. Its homes, and what happens in them, hold it.</summary>
    public AccessGroup ToAccessGroup() => AccessGroup.FromTrusted($"building:{Value:D}");
}
