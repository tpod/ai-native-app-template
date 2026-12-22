using System.Net;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>list_activity filters by access group and by user in SQL that differs per provider.</summary>
public sealed class ListActivityTests(PostgresContainerFixture postgres) : PostgresTestBase(postgres)
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IModelContributor, GroupedRecordContributor>();
        services.AddSingleton<IAccessGroups, TeamsAAndC>();
    }

    [Fact]
    public async Task Query_GroupedRecords_FollowsGroupsOfNewestRow()
    {
        await using var db = NewContext();
        var member = TestUsers.Insert(db, "Åsa", Role.Member);
        db.AddRange(
            Row("mine", member, "team:a"), Row("other", member, "team:ab"), Row("shared", member, "team:b team:c"),
            Row("moved away", member, "team:a"), Row("moved here", member, "team:b"), Row("no group", member, ""), Row("before groups", member, null));
        await db.SaveChangesAsync(Ct);
        db.AddRange(Row("moved away", AdminId, "team:b"), Row("moved here", AdminId, "team:a"));
        await db.SaveChangesAsync(Ct);
        TestAuth.SignIn(Client, member);

        var all = await Query("list_activity", new { aggregateType = new[] { nameof(GroupedRecord) } });
        var own = await Query("list_activity", new { aggregateType = new[] { nameof(GroupedRecord) }, madeBy = new[] { "person" }, userName = "åsa" });

        all.Status.ShouldBe(HttpStatusCode.OK, all.Body.ToString());
        IdsOf(all.Body).ShouldBe(["mine", "moved here", "moved here", "shared"]);
        own.Status.ShouldBe(HttpStatusCode.OK, own.Body.ToString());
        IdsOf(own.Body).ShouldBe(["mine", "moved here", "shared"]);
    }

    private static List<string> IdsOf(System.Text.Json.JsonElement body)
        => [.. body.EnumerateArray().Select(e => e.GetProperty("aggregateId").GetString()!).Order(StringComparer.Ordinal)];

    private static HistoryEntry Row(string id, Guid user, string? groups)
        => new(
            nameof(GroupedRecord), id, 1, "grouped_record.changed", 1, "{}", DateTimeOffset.UnixEpoch, Guid.NewGuid(), "change", "http",
            client: null, user, reason: null, traceId: null, groups, previousAccessGroups: null);

    [ReadPermission("history.read")]
    private sealed class GroupedRecord : AggregateRoot<NoteId>, IAccessGrouped
    {
        public IReadOnlyList<AccessGroup> AccessGroups { get; } = [];
    }

    /// <summary>In the model only: the query reads history, never the table.</summary>
    private sealed class GroupedRecordContributor : IModelContributor
    {
        public string SchemaSql => "";

        public void Configure(ModelBuilder modelBuilder)
            => modelBuilder.Entity<GroupedRecord>(b =>
            {
                b.HasKey(r => r.Id);
                b.Property(r => r.Id).HasConversion(new ValueConverter<NoteId, Guid>(v => v.Value, v => NoteId.FromTrusted(v)));
                b.Ignore(r => r.DomainEvents);
            });
    }

    private sealed class TeamsAAndC : IAccessGroups
    {
        public IReadOnlySet<string> ChangedBy { get; } = new HashSet<string>();

        public Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct)
            => Task.FromResult<IReadOnlySet<AccessGroup>>(new HashSet<AccessGroup> { AccessGroup.Create("team:a").AsT0, AccessGroup.Create("team:c").AsT0 });
    }
}
