using System.Text.Json.Nodes;
using AppTemplate.Api.Actions.Preview;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>The access group filter runs in the database on Postgres too. SQLite alone would not prove the translation.</summary>
public sealed class VisibleToTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    protected override void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IModelContributor, GroupedThingContributor>();

    [Fact]
    public async Task VisibleTo_SeveralGroups_TranslatesAndFilters()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync(new GroupedThingContributor().SchemaSql, Ct);
        db.AddRange(Thing("one", "team:a"), Thing("shared", "team:b", "team:c"), Thing("other", "team:d"), Thing("nobody's"));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var access = new RecordAccess(
            new CurrentUser(UserId.From(AdminId), new HashSet<Role> { Role.Member }, AppScopes.All),
            new HashSet<AccessGroup> { Group("team:a"), Group("team:c") });

        var visible = await db.Set<GroupedThing>().AsNoTracking().VisibleTo(access).ToListAsync(Ct);

        visible.Select(t => t.Name).ShouldBe(["one", "shared"], ignoreOrder: true);
        visible.Single(t => t.Name == "shared").AccessGroups.Select(g => g.Value).ShouldBe(["team:b", "team:c"]);
    }

    [Fact]
    public void ChangeSet_GroupsArray_ListsElementValues()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(Thing("shared", "team:b", "team:c"));

        var change = ChangeSetReader.Read(db.ChangeTracker).Single(c => c.Field == "accessGroups");

        change.After.ShouldBeOfType<JsonArray>().Select(g => g!.GetValue<string>()).ShouldBe(["team:b", "team:c"]);
    }

    private static GroupedThing Thing(string name, params string[] groups)
        => new() { Id = Guid.NewGuid(), Name = name, AccessGroups = [.. groups.Select(Group)] };

    private static AccessGroup Group(string value) => AccessGroup.Create(value).AsT0;

    private sealed class GroupedThing : IAccessGrouped
    {
        public Guid Id { get; init; }

        public required string Name { get; init; }

        public required IReadOnlyList<AccessGroup> AccessGroups { get; init; }
    }

    private sealed class GroupedThingContributor : IModelContributor
    {
        public string SchemaSql => """
            CREATE TABLE "GroupedThings" ("Id" uuid PRIMARY KEY, "Name" text NOT NULL, "AccessGroups" varchar(100)[] NOT NULL);
            """;

        public void Configure(ModelBuilder modelBuilder) => modelBuilder.Entity<GroupedThing>().ToTable("GroupedThings");
    }
}
