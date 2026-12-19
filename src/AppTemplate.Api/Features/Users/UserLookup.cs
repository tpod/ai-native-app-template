using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Users;

/// <summary>Database reads shared by the Users actions and the sign-in.</summary>
internal static class UserLookup
{
    /// <summary>The tracked user with this id, roles included, or null.</summary>
    public static Task<User?> Find(Guid id, ActionContext ctx)
    {
        var userId = UserId.From(id);
        return ctx.Db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == userId, ctx.CancellationToken);
    }

    /// <summary>The id of the user this login belongs to, or null.</summary>
    public static Task<UserId?> FindLoginHolder(AppDbContext db, LoginIssuer issuer, LoginSubject subject, CancellationToken ct)
        => db.Users
            .Where(u => u.Logins.Any(l => l.Issuer == issuer && l.Subject == subject))
            .Select(u => (UserId?)u.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Whether some user other than this one is an administrator. The save then depends on the one it found, so two
    /// administrators who are revoked at the same moment cannot each count on the other.
    /// </summary>
    public static async Task<bool> AnotherAdminStays(UserId userId, ActionContext ctx)
    {
        var other = await ctx.Db.Users
            .OrderBy(u => u.Id)
            .FirstOrDefaultAsync(u => u.Id != userId && u.Roles.Any(r => r.Role == Role.Admin), ctx.CancellationToken);
        if (other is null)
        {
            return false;
        }

        ctx.DependOn(other);
        return true;
    }
}
