using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Contractors;

public sealed record ContractorName : IValueObject<ContractorName, string>
{
    public const int MaxLength = 100;

    private ContractorName(string value) => Value = value;

    public string Value { get; }

    public static OneOf<ContractorName, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "contractor_name", "Contractor name", MaxLength).MapT0(text => new ContractorName(text));

    public static ContractorName FromTrusted(string value) => new(value);
}
