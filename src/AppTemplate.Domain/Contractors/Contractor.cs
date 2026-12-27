using System.Text.Json;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Contractors;

/// <summary>Stored as text, so never rename a member.</summary>
public enum ContractorStatus
{
    Active,

    /// <summary>Gets no new jobs. The jobs it has go on.</summary>
    Suspended,
}

/// <summary>
/// A firm that does repairs for the association. Its <see cref="Users"/> are the members of the group
/// <see cref="ContractorId.ToAccessGroup"/>, which its jobs hold.
/// </summary>
[ReadPermission("contractors.read")]
public sealed class Contractor : AggregateRoot<ContractorId>
{
    private readonly List<Certificate> _certificates = [];
    private readonly List<ContractorUser> _users = [];

    // EF only.
    private Contractor() => Name = null!;

    private Contractor(ContractorId id, ContractorName name)
    {
        Id = id;
        Name = name;
        Status = ContractorStatus.Active;
    }

    public ContractorName Name { get; private set; }

    public ContractorStatus Status { get; private set; }

    /// <summary>Also expired ones.</summary>
    public IReadOnlyList<Certificate> Certificates => _certificates;

    public IReadOnlyList<ContractorUser> Users => _users;

    public bool HasUser(UserId userId) => _users.Exists(u => u.UserId == userId);

    /// <param name="currentHolderOfName">Id of the contractor holding this name, or null.</param>
    public static OneOf<Contractor, ContractorNameTaken> Create(ContractorId id, ContractorName name, ContractorId? currentHolderOfName)
    {
        if (currentHolderOfName is { } holder && holder != id)
        {
            return new ContractorNameTaken(name.Value, holder);
        }

        var contractor = new Contractor(id, name);
        contractor.Raise(new ContractorCreated(id.Value, name.Value));
        return contractor;
    }

    public OneOf<Success> AddCertificate(CertificateId id, CertificateKind kind, CertificateReference reference, DateOnly validUntil)
    {
        _certificates.Add(new Certificate(id, kind, reference, validUntil));
        Raise(new ContractorCertificateAdded(Id.Value, id.Value, NameOf(kind), reference.Value, validUntil));
        return new Success();
    }

    public OneOf<Success, ContractorCertificateNotFound> RemoveCertificate(CertificateId id)
    {
        if (_certificates.Find(c => c.Id == id) is not { } certificate)
        {
            return new ContractorCertificateNotFound(Id, id);
        }

        _certificates.Remove(certificate);
        Raise(new ContractorCertificateRemoved(Id.Value, id.Value, NameOf(certificate.Kind), certificate.Reference.Value, certificate.ValidUntil));
        return new Success();
    }

    public OneOf<Success> Suspend()
    {
        if (Status != ContractorStatus.Suspended)
        {
            Status = ContractorStatus.Suspended;
            Raise(new ContractorSuspended(Id.Value));
        }

        return new Success();
    }

    public OneOf<Success> Reinstate()
    {
        if (Status != ContractorStatus.Active)
        {
            Status = ContractorStatus.Active;
            Raise(new ContractorReinstated(Id.Value));
        }

        return new Success();
    }

    public OneOf<Success, UserRoleMissing> AddUser(User user)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!user.HasRole(Role.Contractor))
        {
            return new UserRoleMissing(user.Id, Role.Contractor);
        }

        if (!HasUser(user.Id))
        {
            _users.Add(new ContractorUser(user.Id));
            Raise(new ContractorUserAdded(Id.Value, user.Id.Value));
        }

        return new Success();
    }

    public OneOf<Success> RemoveUser(UserId userId)
    {
        if (_users.RemoveAll(u => u.UserId == userId) > 0)
        {
            Raise(new ContractorUserRemoved(Id.Value, userId.Value));
        }

        return new Success();
    }

    private static string NameOf(CertificateKind kind) => JsonNamingPolicy.SnakeCaseLower.ConvertName(kind.ToString());
}
