using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Text mapped with <c>IsCaseInsensitive()</c> compares without case on Postgres (citext), as NOCASE does on SQLite.</summary>
public sealed class CaseInsensitiveTextTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    [Fact]
    public async Task Where_NameDiffersOnlyInCase_Matches()
    {
        await using var db = NewContext();
        TestUsers.Insert(db, "Alpha");
        TestUsers.Insert(db, "Beta");
        var name = UserName.Create("ALPHA").AsT0;

        var found = await db.Users.AsNoTracking().Where(u => u.Name == name).Select(u => u.Name).ToListAsync(Ct);

        found.ShouldHaveSingleItem().Value.ShouldBe("Alpha");
    }
}
