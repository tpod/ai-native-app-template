using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Data;

public sealed class UserPersistenceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static User NewUser(string subject)
        => User.Register(
            UserId.From(Guid.NewGuid()), UserName.Create("Alice").AsT0, LoginIssuer.Create("test").AsT0, LoginSubject.Create(subject).AsT0, null).AsT0;

    [Fact]
    public async Task SaveAndReload_UserWithLoginAndTwoRoles_RoundTrips()
    {
        using var db = new SqliteTestDatabase();
        db.Migrate();
        var user = NewUser("alice");
        user.GrantRole(Role.Admin, changer: null, DateTimeOffset.UnixEpoch);
        user.GrantRole(Role.Viewer, changer: null, DateTimeOffset.UnixEpoch);
        await using (var c = db.NewContext())
        {
            c.Users.Add(user);
            await c.SaveChangesAsync(Ct);
        }

        await using var c2 = db.NewContext();
        var loaded = await c2.Users.Include(u => u.Logins).Include(u => u.Roles).SingleAsync(u => u.Id == user.Id, Ct);
        loaded.Name.Value.ShouldBe("Alice");
        var login = loaded.Logins.ShouldHaveSingleItem();
        login.Issuer.Value.ShouldBe("test");
        login.Subject.Value.ShouldBe("alice");
        loaded.Roles.Select(r => r.Role).ShouldBe([Role.Admin, Role.Viewer], ignoreOrder: true);
    }

    [Fact]
    public async Task Save_SameIssuerAndSubjectTwice_Throws()
    {
        using var db = new SqliteTestDatabase();
        db.Migrate();
        await using (var c = db.NewContext())
        {
            c.Users.Add(NewUser("alice"));
            await c.SaveChangesAsync(Ct);
        }

        await using var c2 = db.NewContext();
        c2.Users.Add(NewUser("alice"));
        await Should.ThrowAsync<DbUpdateException>(() => c2.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Save_SubjectDifferingOnlyInCase_IsAllowed()
    {
        using var db = new SqliteTestDatabase();
        db.Migrate();
        await using var c = db.NewContext();
        c.Users.AddRange(NewUser("alice"), NewUser("Alice"));

        (await c.SaveChangesAsync(Ct)).ShouldBeGreaterThan(0);

        (await c.Users.CountAsync(Ct)).ShouldBe(2);
    }
}
