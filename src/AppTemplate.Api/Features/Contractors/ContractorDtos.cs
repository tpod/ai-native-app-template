using AppTemplate.Domain.Contractors;

namespace AppTemplate.Api.Features.Contractors;

/// <summary>What every action on a contractor returns.</summary>
public sealed record ContractorDto(
    Guid Id, string Name, ContractorStatus Status, int Version, IReadOnlyList<CertificateDto> Certificates, IReadOnlyList<Guid> UserIds)
{
    public static ContractorDto From(Contractor contractor)
    {
        ArgumentNullException.ThrowIfNull(contractor);
        return new(
            contractor.Id.Value, contractor.Name.Value, contractor.Status, contractor.Version,
            CertificateDto.From(contractor.Certificates), [.. contractor.Users.Select(u => u.UserId.Value)]);
    }
}

/// <param name="ValidUntil">The last day it is valid.</param>
public sealed record CertificateDto(Guid Id, CertificateKind Kind, string Reference, DateOnly ValidUntil)
{
    /// <summary>By kind, the one that lasts longest first.</summary>
    internal static IReadOnlyList<CertificateDto> From(IEnumerable<Certificate> certificates)
        => [.. certificates
            .OrderBy(c => c.Kind).ThenByDescending(c => c.ValidUntil).ThenBy(c => c.Id.Value)
            .Select(c => new CertificateDto(c.Id.Value, c.Kind, c.Reference.Value, c.ValidUntil))];
}

/// <summary>What <c>get_contractor</c> returns: the people by name, too.</summary>
public sealed record ContractorDetailDto(
    Guid Id, string Name, ContractorStatus Status, int Version, IReadOnlyList<CertificateDto> Certificates, IReadOnlyList<ContractorUserDto> Users, int OpenJobs);

public sealed record ContractorUserDto(Guid Id, string Name);

/// <summary>One row of <c>list_contractors</c>.</summary>
/// <param name="GasRegisteredUntil">The last day that any gas registration covers, also one in the past. Null without any.</param>
/// <param name="InsuredUntil">The same for liability insurance.</param>
/// <param name="OpenJobs">Its work orders that are not finished, in every building.</param>
public sealed record ContractorSummaryDto(Guid Id, string Name, ContractorStatus Status, DateOnly? GasRegisteredUntil, DateOnly? InsuredUntil, int OpenJobs);
