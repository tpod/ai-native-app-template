using AppTemplate.Api.Actions.Preview;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Data;

/// <summary>What the mapping must do for every aggregate, shown on users. Their own columns are in <see cref="UserPersistenceTests"/>.</summary>
public sealed class PersistenceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static User NewUser(string name)
        => User.Register(
            UserId.From(Guid.NewGuid()), UserName.Create(name).AsT0, LoginIssuer.Create("test").AsT0, LoginSubject.Create(name).AsT0, null).AsT0;

    [Fact]
    public async Task SaveChanges_ConcurrentVersionBump_SecondThrowsConcurrency()
    {
        using var db = new SqliteTestDatabase();
        db.Migrate();
        await using (var seed = db.NewContext())
        {
            seed.Users.Add(NewUser("Alpha"));
            await seed.SaveChangesAsync(Ct);
        }

        await using var c1 = db.NewContext();
        await using var c2 = db.NewContext();
        var u1 = await c1.Users.SingleAsync(Ct);
        var u2 = await c2.Users.SingleAsync(Ct);
        ((IAggregateRoot)u1).IncrementVersion();
        ((IAggregateRoot)u2).IncrementVersion();

        await c1.SaveChangesAsync(Ct);
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => c2.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Query_NameDiffersOnlyInCase_Matches()
    {
        using var db = new SqliteTestDatabase();
        db.Migrate();
        await using (var c = db.NewContext())
        {
            c.Users.Add(NewUser("Alpha"));
            await c.SaveChangesAsync(Ct);
        }

        await using var c2 = db.NewContext();
        var lower = UserName.Create("alpha").AsT0;
        (await c2.Users.AnyAsync(u => u.Name == lower, Ct)).ShouldBeTrue();
    }

    [Fact]
    public void ChangeSet_AddedRootWithChildren_ListsAllFieldsIncludingTheParentId()
    {
        using var db = new SqliteTestDatabase();
        db.Migrate();
        using var ctx = db.NewContext();
        var user = NewUser("Alpha");
        user.GrantRole(Role.Viewer, changer: null, DateTimeOffset.UnixEpoch);
        ctx.Users.Add(user);

        var changes = ChangeSetReader.Read(ctx.ChangeTracker);

        changes.ShouldAllBe(c => c.Op == "added" && c.Before == null);
        changes.Select(c => $"{c.Entity}.{c.Field}").ShouldBe(
            [
                "User.id", "User.name",
                "UserLogin.issuer", "UserLogin.subject", "UserLogin.userId",
                "UserRole.role", "UserRole.userId",
            ],
            ignoreOrder: false);
        changes.Where(c => c.Field == "userId").ShouldAllBe(c => c.After!.GetValue<string>() == user.Id.Value.ToString("D"));
        changes.Single(c => c.Field == "role").After!.GetValue<string>().ShouldBe("Viewer");
    }

    [Fact]
    public async Task Model_AfterMigrations_HasNoPendingChanges()
    {
        using var db = new SqliteTestDatabase();
        await using var c = db.NewContext();
        c.Database.HasPendingModelChanges().ShouldBeFalse();
        await Task.CompletedTask;
    }
}
