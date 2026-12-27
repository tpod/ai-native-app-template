using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Buildings;

public sealed record BuildingAddress : IValueObject<BuildingAddress, string>
{
    public const int MaxLength = 200;

    private BuildingAddress(string value) => Value = value;

    public string Value { get; }

    public static OneOf<BuildingAddress, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "building_address", "Address", MaxLength).MapT0(text => new BuildingAddress(text));

    public static BuildingAddress FromTrusted(string value) => new(value);
}
