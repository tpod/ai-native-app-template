using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Homes;

/// <summary>What people call the home within its building: "Flat 12".</summary>
public sealed record HomeLabel : IValueObject<HomeLabel, string>
{
    public const int MaxLength = 50;

    private HomeLabel(string value) => Value = value;

    public string Value { get; }

    public static OneOf<HomeLabel, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "home_label", "Label", MaxLength).MapT0(text => new HomeLabel(text));

    public static HomeLabel FromTrusted(string value) => new(value);
}
