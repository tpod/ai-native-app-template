using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Contractors;

/// <summary>The number on the certificate, with which anyone can check it at the body that issued it.</summary>
public sealed record CertificateReference : IValueObject<CertificateReference, string>
{
    public const int MaxLength = 50;

    private CertificateReference(string value) => Value = value;

    public string Value { get; }

    public static OneOf<CertificateReference, ValidationError> Create(string? raw)
        => PlainText.Check(raw, "certificate_reference", "Reference", MaxLength).MapT0(text => new CertificateReference(text));

    public static CertificateReference FromTrusted(string value) => new(value);
}
