using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth;

/// <summary>The calling user with the roles the database holds right now. A handler reads it from <c>ActionContext.User</c>.</summary>
/// <param name="Scopes">What the caller may do on the user's behalf; every scope for a web session.</param>
public sealed record CurrentUser(UserId Id, IReadOnlySet<Role> Roles, IReadOnlySet<string> Scopes)
{
    public bool IsAdmin => Roles.Contains(Role.Admin);

    /// <summary>Whether the roles grant <paramref name="permission"/>. Null means nothing declared one, so only an administrator may.</summary>
    public bool Can(string? permission) => permission is null ? IsAdmin : RolePermissions.Grants(Roles, permission);
}
