using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Users;

// Ids and roles only: history is append-only, so names and logins must not end up in it. Not webhook events.

[Event("user.registered", 1)]
public sealed record UserRegistered(Guid UserId) : IDomainEvent;

/// <param name="Role">The lowercase role name, e.g. <c>member</c>.</param>
[Event("user.role_granted", 1)]
public sealed record UserRoleGranted(Guid UserId, string Role) : IDomainEvent;

/// <param name="Role">The lowercase role name, e.g. <c>member</c>.</param>
[Event("user.role_revoked", 1)]
public sealed record UserRoleRevoked(Guid UserId, string Role) : IDomainEvent;
