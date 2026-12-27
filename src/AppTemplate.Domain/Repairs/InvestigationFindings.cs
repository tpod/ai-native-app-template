using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Repairs;

/// <summary>The written summary of an investigation, which the tenant gets.</summary>
public sealed record InvestigationFindings : IValueObject<InvestigationFindings, string>
{
    public const int MaxLength = 4000;

    private InvestigationFindings(string value) => Value = value;

    public string Value { get; }

    public static OneOf<InvestigationFindings, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "investigation_findings", "Findings", MaxLength).MapT0(text => new InvestigationFindings(text));

    public static InvestigationFindings FromTrusted(string value) => new(value);
}
