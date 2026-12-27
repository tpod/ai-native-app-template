using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Buildings;

[Event("building.created", 1)]
public sealed record BuildingCreated(Guid BuildingId, string Name, string Address) : IDomainEvent;

[Event("building.renamed", 1)]
public sealed record BuildingRenamed(Guid BuildingId, string OldName, string NewName) : IDomainEvent;

[Event("building.officer_added", 1)]
public sealed record BuildingOfficerAdded(Guid BuildingId, Guid UserId) : IDomainEvent;

[Event("building.officer_removed", 1)]
public sealed record BuildingOfficerRemoved(Guid BuildingId, Guid UserId) : IDomainEvent;

[Event("building.archived", 1)]
public sealed record BuildingArchived(Guid BuildingId) : IDomainEvent;
