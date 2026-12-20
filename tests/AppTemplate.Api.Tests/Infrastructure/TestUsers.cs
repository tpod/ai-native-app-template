using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Tests.Infrastructure;

/// <summary>
/// Users written straight to the database, without events or history, so tests that count history and outbox rows see
/// only what they did themselves.
/// </summary>
/// <remarks>Also linked into AppTemplate.Api.PostgresTests, so it uses only public types.</remarks>
public static class TestUsers
{
    public const string AdminName = "test-admin";

    public static Guid Insert(AppDbContext db, string name, params Role[] roles)
    {
        ArgumentNullException.ThrowIfNull(db);
        var id = Guid.NewGuid();
        var user = User.Register(
            UserId.From(id), UserName.Create(name).AsT0, LoginIssuer.Create("test").AsT0, LoginSubject.Create(name).AsT0, null).AsT0;
        foreach (var role in roles)
        {
            user.GrantRole(role, changer: null, DateTimeOffset.UnixEpoch);
        }

        db.Users.Add(user);
        db.SaveChanges();
        return id;
    }

    /// <summary>Gives the user exactly <paramref name="roles"/>, without changing its version.</summary>
    public static void SetRoles(AppDbContext db, Guid userId, params Role[] roles)
    {
        ArgumentNullException.ThrowIfNull(db);
        var id = UserId.From(userId);
        var user = db.Users.Include(u => u.Roles).Single(u => u.Id == id);
        foreach (var role in user.Roles.Select(r => r.Role).Except(roles).ToList())
        {
            user.RevokeRole(role, otherAdmins: 1, changer: null, DateTimeOffset.UnixEpoch);
        }

        foreach (var role in roles)
        {
            user.GrantRole(role, changer: null, DateTimeOffset.UnixEpoch);
        }

        db.SaveChanges();
    }

    /// <summary>Gives the user a new version, as any committed change to them does.</summary>
    public static void BumpVersion(AppDbContext db, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(db);
        var id = UserId.From(userId);
        ((IAggregateRoot)db.Users.Single(u => u.Id == id)).IncrementVersion();
        db.SaveChanges();
    }
}
