using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Homes;

/// <remarks>The events about a tenant hold their user id and never their name.</remarks>
[Event("home.added", 1)]
public sealed record HomeAdded(Guid HomeId, Guid BuildingId, string Label) : IDomainEvent;

[Event("home.tenant_moved_in", 1)]
public sealed record TenantMovedIn(Guid HomeId, Guid TenancyId, Guid TenantId, DateOnly From) : IDomainEvent;

[Event("home.tenant_moved_out", 1)]
public sealed record TenantMovedOut(Guid HomeId, Guid TenancyId, Guid TenantId, DateOnly To) : IDomainEvent;
