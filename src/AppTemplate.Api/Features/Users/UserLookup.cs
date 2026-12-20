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
    /// How many users other than this one are administrators, counted up to <see cref="UserRules.MinimumAdmins"/>. The
    /// save then depends on those it counted, so administrators who are revoked at the same moment cannot count on each
    /// other.
    /// </summary>
    public static async Task<int> CountAdminsWhoStay(UserId userId, ActionContext ctx)
    {
        var others = await ctx.Db.Users
            .Where(u => u.Id != userId && u.Roles.Any(r => r.Role == Role.Admin))
            .OrderBy(u => u.Id)
            .Take(UserRules.MinimumAdmins)
            .ToListAsync(ctx.CancellationToken);
        foreach (var other in others)
        {
            ctx.DependOn(other);
        }

        return others.Count;
    }

    /// <summary>The caller, for the rules about who changes roles. Null when the system calls.</summary>
    public static RoleChanger? ChangerOf(ActionContext ctx) => ctx.User is { } user ? new RoleChanger(user.Id, user.IsAdmin) : null;
}
