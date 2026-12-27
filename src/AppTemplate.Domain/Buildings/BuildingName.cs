using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Buildings;

public sealed record BuildingName : IValueObject<BuildingName, string>
{
    public const int MaxLength = 100;

    private BuildingName(string value) => Value = value;

    public string Value { get; }

    public static OneOf<BuildingName, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "building_name", "Building name", MaxLength).MapT0(text => new BuildingName(text));

    public static BuildingName FromTrusted(string value) => new(value);
}
