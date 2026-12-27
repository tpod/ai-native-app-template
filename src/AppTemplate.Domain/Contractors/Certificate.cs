using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Contractors;

/// <summary>Stored as text, so never rename a member.</summary>
public enum CertificateKind
{
    /// <summary>The firm is on the Gas Safe Register, without which nobody may work on gas.</summary>
    GasRegistration,

    LiabilityInsurance,
}

/// <summary>Proof that a contractor may do some work, up to and including a day. A renewed one is a new certificate.</summary>
public sealed class Certificate : Entity<CertificateId>
{
    // EF only.
    private Certificate() => Reference = null!;

    internal Certificate(CertificateId id, CertificateKind kind, CertificateReference reference, DateOnly validUntil)
    {
        Id = id;
        Kind = kind;
        Reference = reference;
        ValidUntil = validUntil;
    }

    public CertificateKind Kind { get; private set; }

    public CertificateReference Reference { get; private set; }

    /// <summary>The last day it is valid.</summary>
    public DateOnly ValidUntil { get; private set; }
}
