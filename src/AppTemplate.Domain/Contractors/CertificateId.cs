using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Contractors;

public readonly record struct CertificateId : IValueObject<CertificateId, Guid>
{
    private CertificateId(Guid value) => Value = value;

    public Guid Value { get; }

    public static CertificateId From(Guid value) => new(value);

    public static CertificateId FromTrusted(Guid value) => new(value);
}
