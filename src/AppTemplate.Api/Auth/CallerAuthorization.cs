using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Auth;

/// <summary>Who may do what. The pipeline and the MCP tool list share this one rule.</summary>
public static class CallerAuthorization
{
    /// <summary>Reads the user's roles, or null when the user does not exist.</summary>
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
        return user is null ? null : new CurrentUser(identity.UserId, user.Roles.ToHashSet(), identity.Scopes);
    }

    /// <summary>Null when the user may call the action. The roles must grant its permission, and the scopes must allow its kind.</summary>
    public static AppError? Check(ActionDescriptor action, CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(user);
        if (!user.Can(action.Permission))
        {
            return AuthForbidden.For(action.Permission, user);
        }

        var required = action.Kind == ActionKind.Query ? AppScopes.Read : AppScopes.Write;
        return user.Scopes.Contains(required) || user.Scopes.Contains(AppScopes.Write)
            ? null
            : new AuthInsufficientScope(required, [.. user.Scopes.Order(StringComparer.Ordinal)]);
    }
}
