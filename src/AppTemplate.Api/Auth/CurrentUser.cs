using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Auth;

/// <summary>The calling user with the roles the database holds right now. A handler reads it from <c>ActionContext.User</c>.</summary>
/// <param name="Scopes">What the caller may do on the user's behalf; every scope for a web session.</param>
/// <param name="Agent">Set when an agent that the user connected calls for them.</param>
public sealed record CurrentUser(UserId Id, IReadOnlySet<Role> Roles, IReadOnlySet<string> Scopes, AgentLimit? Agent = null)
{
    /// <summary>About the user, also when their agent calls. To ask what the call may do, use <see cref="Can"/>.</summary>
    public bool IsAdmin => Roles.Contains(Role.Admin);

    /// <summary>
    /// Whether the call may use <paramref name="permission"/>: the roles grant it and, for an agent, its connection allows it
    /// too. Null means nothing declared one, so only an administrator may, and never an agent.
    /// </summary>
    public bool Can(string? permission)
        => RolesGrant(permission) && (Agent is null || (permission is not null && Agent.Permissions.Contains(permission)));

    /// <summary>Whether the user themselves may, whatever their agent is limited to. Only for explaining a refusal.</summary>
    public bool RolesGrant(string? permission) => permission is null ? IsAdmin : RolePermissions.Grants(Roles, permission);
}

/// <summary>What the calling agent may do at most.</summary>
public sealed record AgentLimit(AgentConnectionId ConnectionId, IReadOnlySet<string> Permissions);
