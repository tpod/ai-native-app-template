using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Repairs;

/// <summary>What is wrong, in the tenant's own words.</summary>
public sealed record RepairDescription : IValueObject<RepairDescription, string>
{
    public const int MaxLength = 2000;

    private RepairDescription(string value) => Value = value;

    public string Value { get; }

    public static OneOf<RepairDescription, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "repair_description", "Description", MaxLength).MapT0(text => new RepairDescription(text));

    public static RepairDescription FromTrusted(string value) => new(value);
}
