using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Auth;

/// <summary>Who may do what. The pipeline and the MCP tool list share this one rule.</summary>
public static class CallerAuthorization
{
    /// <summary>
    /// Reads the user's roles and the limits of the agent that calls for them. Null when the user does not exist, or their
    /// agent is not connected any more.
    /// </summary>
    /// <remarks>
    /// Untracked on purpose. A tracked user would join the aggregate versions a preview token binds, so a role change
    /// would make that user's unrelated previews stale.
    /// </remarks>
    public static async Task<CurrentUser?> LoadAsync(AppDbContext db, CallerIdentity identity, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(identity);
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == identity.UserId)
            .Select(u => new { Roles = u.Roles.Select(r => r.Role).ToList() })
            .FirstOrDefaultAsync(ct);
        if (user is null)
        {
            return null;
        }

        var caller = new CurrentUser(identity.UserId, user.Roles.ToHashSet(), identity.Scopes);
        if (identity.AgentConnectionId is not { } connectionId)
        {
            return caller;
        }

        var permissions = await db.AgentConnections.AsNoTracking()
            .Where(c => c.Id == connectionId && c.UserId == identity.UserId && !c.IsDisconnected)
            .Select(c => c.Permissions)
            .FirstOrDefaultAsync(ct);
        return permissions is null
            ? null
            : caller with { Agent = new AgentLimit(connectionId, permissions.Names.ToHashSet(StringComparer.Ordinal)) };
    }

    /// <summary>Null when the user may call the action. The roles must grant its permission, and the scopes must allow its kind.</summary>
    public static AppError? Check(ActionDescriptor action, CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(user);
        if (!user.Can(action.Permission))
        {
            return user.RolesGrant(action.Permission) ? new AuthAgentLimited(action.Permission) : AuthForbidden.For(action.Permission, user);
        }

        return action.Kind == ActionKind.Query ? CheckReadScope(user) : CheckScope(user, AppScopes.Write);
    }

    /// <summary>Null when the user's scopes allow reading, for what is not an action but still shows something.</summary>
    public static AppError? CheckReadScope(CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return CheckScope(user, AppScopes.Read);
    }

    private static AuthInsufficientScope? CheckScope(CurrentUser user, string required)
        => user.Scopes.Contains(required) || user.Scopes.Contains(AppScopes.Write)
            ? null
            : new AuthInsufficientScope(required, [.. user.Scopes.Order(StringComparer.Ordinal)]);
}
