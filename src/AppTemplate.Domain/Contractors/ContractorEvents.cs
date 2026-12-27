using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Contractors;

/// <remarks>The name is that of a firm. The people of the firm appear by their user id only.</remarks>
[Event("contractor.created", 1)]
public sealed record ContractorCreated(Guid ContractorId, string Name) : IDomainEvent;

/// <param name="Kind">The kind in snake case, e.g. <c>gas_registration</c>.</param>
[Event("contractor.certificate_added", 1)]
public sealed record ContractorCertificateAdded(Guid ContractorId, Guid CertificateId, string Kind, string Reference, DateOnly ValidUntil) : IDomainEvent;

/// <param name="Kind">The kind in snake case, e.g. <c>gas_registration</c>.</param>
[Event("contractor.certificate_removed", 1)]
public sealed record ContractorCertificateRemoved(Guid ContractorId, Guid CertificateId, string Kind, string Reference, DateOnly ValidUntil) : IDomainEvent;

[Event("contractor.suspended", 1)]
public sealed record ContractorSuspended(Guid ContractorId) : IDomainEvent;

[Event("contractor.reinstated", 1)]
public sealed record ContractorReinstated(Guid ContractorId) : IDomainEvent;

[Event("contractor.user_added", 1)]
public sealed record ContractorUserAdded(Guid ContractorId, Guid UserId) : IDomainEvent;

[Event("contractor.user_removed", 1)]
public sealed record ContractorUserRemoved(Guid ContractorId, Guid UserId) : IDomainEvent;
