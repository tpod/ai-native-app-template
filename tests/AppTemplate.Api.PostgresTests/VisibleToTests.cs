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
    public async Task VisibleTo_TwoGroups_TranslatesAndFilters()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.ExecuteSqlRawAsync(new GroupedThingContributor().SchemaSql, Ct);
        db.AddRange(Thing("team:a"), Thing("team:b"), Thing("team:c"));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();
        var access = new RecordAccess(
            new CurrentUser(UserId.From(AdminId), new HashSet<Role> { Role.Member }, AppScopes.All),
            new HashSet<AccessGroup> { Group("team:a"), Group("team:c") });

        var visible = await db.Set<GroupedThing>().AsNoTracking().VisibleTo(access).ToListAsync(Ct);

        visible.Select(t => t.AccessGroup.Value).ShouldBe(["team:a", "team:c"], ignoreOrder: true);
    }

    private static GroupedThing Thing(string group) => new() { Id = Guid.NewGuid(), AccessGroup = Group(group) };

    private static AccessGroup Group(string value) => AccessGroup.Create(value).AsT0;

    private sealed class GroupedThing : IAccessGrouped
    {
        public Guid Id { get; init; }

        public required AccessGroup AccessGroup { get; init; }
    }

    private sealed class GroupedThingContributor : IModelContributor
    {
        public string SchemaSql => """CREATE TABLE "GroupedThings" ("Id" uuid PRIMARY KEY, "AccessGroup" varchar(100) NOT NULL);""";

        public void Configure(ModelBuilder modelBuilder) => modelBuilder.Entity<GroupedThing>().ToTable("GroupedThings");
    }
}
