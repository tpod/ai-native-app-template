using System.Net;
using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Settings;
using AppTemplate.Domain.Users;
using AppTemplate.Domain.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary>Like get_history, list_activity is about every aggregate, so it is tested on the Notes fixture and on users.</summary>
public sealed class ListActivityTests : ApiTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        GroupedNoteFixture.Register(services);
        TestSettings.Register(services);
    }

    [Fact]
    public async Task ListActivity_SettingChange_ShowsRecordName()
    {
        (await PreviewAndExecute("change_setting", new { name = "test.limit", value = "12" })).execute.ShouldSucceed();

        var q = await Query("list_activity", new { aggregateType = new[] { "SettingRecord" } });

        q.ShouldSucceed();
        q.Body.EnumerateArray().ShouldHaveSingleItem().GetProperty("recordName").GetString().ShouldBe("Test limit");
    }

    [Fact]
    [Covers("list_activity", Case.HappyPath)]
    public async Task Query_SeveralRecords_ReturnsNewestFirstWithRecordAndUser()
    {
        var note = await CreateNote("hello");
        var user = Factory.CreateUser("bob");
        (await PreviewAndExecute("grant_role", new { userId = user, role = "member" })).execute.ShouldSucceed();

        var q = await Query("list_activity", new { });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(2);
        var (granted, created) = (q.Body[0], q.Body[1]);
        granted.GetProperty("aggregateType").GetString().ShouldBe("User");
        granted.GetProperty("aggregateId").GetGuid().ShouldBe(user);
        granted.GetProperty("recordName").GetString().ShouldBe("bob");
        granted.GetProperty("change").GetProperty("userName").GetString().ShouldBe(TestUsers.AdminName);
        granted.GetProperty("change").GetProperty("action").GetString().ShouldBe("grant_role");
        created.GetProperty("aggregateType").GetString().ShouldBe("Note");
        created.GetProperty("aggregateId").GetString().ShouldBe(note);
        created.GetProperty("recordName").ValueKind.ShouldBe(JsonValueKind.Null);
        created.GetProperty("change").GetProperty("eventType").GetString().ShouldBe("note.created");
    }

    [Fact]
    public async Task Query_AggregateType_ReturnsThatTypeOnly()
    {
        await CreateNote("hello");
        await CreateGroupedNote("team:a");

        var q = await Query("list_activity", new { aggregateType = new[] { "note" } });

        TypesOf(q).ShouldBe(["Note"]);
    }

    [Fact]
    public async Task Query_MadeBy_ReturnsThoseCallersOnly()
    {
        await CreateNote("by a person");
        await Factory.Services.GetRequiredService<ActionRunner>()
            .RunAsync("fixture_create_note", new { text = "by the system" }, null, TestContext.Current.CancellationToken, Cause.Job("test"));

        ChannelsOf(await Query("list_activity", new { madeBy = new[] { "person" } })).ShouldBe(["http"]);
        ChannelsOf(await Query("list_activity", new { madeBy = new[] { "system" } })).ShouldBe(["in_process"]);
        ChannelsOf(await Query("list_activity", new { madeBy = new[] { "agent" } })).ShouldBeEmpty();
        ChannelsOf(await Query("list_activity", new { madeBy = new[] { "person", "system" } })).ShouldBe(["in_process", "http"]);
    }

    [Fact]
    public async Task Query_UserName_ReturnsChangesByMatchingUsers()
    {
        var alice = Factory.CreateUser("Alice", Role.Admin);
        await CreateNote("by the administrator");
        SignInAs(alice);
        await CreateNote("by alice");

        var q = await Query("list_activity", new { userName = " ALI " });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(1);
        q.Body[0].GetProperty("change").GetProperty("userId").GetGuid().ShouldBe(alice);
    }

    [Fact]
    public async Task Query_LimitThenBeforeId_ReturnsNextPage()
    {
        var first = await CreateNote("first");
        var second = await CreateNote("second");

        var newest = await Query("list_activity", new { limit = 1 });
        var older = await Query("list_activity", new { limit = 1, beforeId = newest.Body[0].GetProperty("change").GetProperty("id").GetInt64() });

        IdsOf(newest).ShouldBe([second]);
        IdsOf(older).ShouldBe([first]);
    }

    [Fact]
    public async Task Query_TypeCallerMayNotRead_IsLeftOut()
    {
        await CreateNote("hello");
        await CreateGroupedNote("team:a");
        var victor = Factory.CreateUser("victor", Role.Viewer);
        Groups.Set(victor, "team:a");
        SignInAs(victor);

        TypesOf(await Query("list_activity", new { })).ShouldBe(["GroupedNote"]);
    }

    [Fact]
    [Covers("list_activity", "auth.forbidden")]
    public async Task Query_FilterOnTypeCallerMayNotRead_ReturnsForbidden()
    {
        SignInAs(Factory.CreateUser("victor", Role.Viewer));

        var q = await Query("list_activity", new { aggregateType = new[] { "Note" } });

        q.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        q.Body.GetProperty("details").GetProperty("permission").GetString().ShouldBe("notes.read");
    }

    [Fact]
    [Covers("list_activity", "history.unknown_aggregate_type")]
    public async Task Query_UnknownType_ReturnsUnknownAggregateType()
        => (await Query("list_activity", new { aggregateType = new[] { "Invoice" } }))
            .ShouldFailWith("history.unknown_aggregate_type", HttpStatusCode.BadRequest);

    [Fact]
    [Covers("list_activity", "validation.failed")]
    public async Task Query_LimitZero_ReturnsValidationFailed()
        => (await Query("list_activity", new { limit = 0 })).ShouldHaveFieldError("limit", "history.limit_out_of_range");

    [Fact]
    public async Task Query_LongUserName_ReturnsValidationFailed()
        => (await Query("list_activity", new { userName = new string('a', 201) })).ShouldHaveFieldError("userName", "history.user_name_too_long");

    [Fact]
    public async Task Query_RecordOfOtherGroup_IsLeftOut()
    {
        var (alice, bob) = CreateTeams();
        // One group's name is the start of the other's.
        var ofA = await CreateGroupedNote("team:a");
        await CreateGroupedNote("team:ab");

        IdsOf(await ActivityAs(alice)).ShouldBe([ofA]);
        IdsOf(await ActivityAs(bob)).ShouldBeEmpty();
        IdsOf(await ActivityAs(Factory.AdminId)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Query_RecordMovedAway_FollowsNewestGroup()
    {
        var (alice, bob) = CreateTeams();
        var id = await CreateGroupedNote("team:a");
        (await PreviewAndExecute("fixture_move_grouped_note", new { noteId = id, group = "team:b" })).execute.ShouldSucceed();

        IdsOf(await ActivityAs(alice)).ShouldBeEmpty();
        IdsOf(await ActivityAs(bob)).ShouldBe([id, id]);
    }

    [Fact]
    public async Task Query_RecordInSeveralGroups_IsVisibleToEach()
    {
        var (alice, bob) = CreateTeams();
        var id = await CreateGroupedNote("team:a");
        (await PreviewAndExecute("fixture_share_grouped_note", new { noteId = id, group = "team:b" })).execute.ShouldSucceed();

        IdsOf(await ActivityAs(alice)).ShouldBe([id, id]);
        IdsOf(await ActivityAs(bob)).ShouldBe([id, id]);
    }

    [Fact]
    public async Task Query_GroupedTypeRowWithoutGroup_IsForAdministratorsOnly()
    {
        var (alice, _) = CreateTeams();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.History.Add(new HistoryEntry(
                "GroupedNote", Guid.NewGuid().ToString(), 1, "grouped_note.created", 1, "{}", Factory.Time.GetUtcNow(), Guid.NewGuid(), "old", "http",
                null, null, null, null, accessGroups: null, previousAccessGroups: null));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        IdsOf(await ActivityAs(alice)).ShouldBeEmpty();
        IdsOf(await ActivityAs(Factory.AdminId)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Query_WebhookSubscription_IsNamedByHostOnly()
    {
        var url = "https://hooks.example.com/secret-path?token=abc";
        using (var scope = Factory.Services.CreateScope())
        {
            var names = scope.ServiceProvider.GetServices<IRecordNames>().Single(n => n.AggregateType == "WebhookSubscription");
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var subscription = WebhookSubscription.Create(
                WebhookSubscriptionId.From(Guid.NewGuid()),
                WebhookUrl.Create(url).AsT0,
                EventFilter.Create(["*"], new HashSet<string>()).AsT0,
                ["hooks.example.com"]).AsT0;
            db.Add(subscription);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);

            var found = await names.FindAsync(db, [subscription.Id.Value, Guid.NewGuid()], TestContext.Current.CancellationToken);

            found.ShouldBe(new Dictionary<Guid, string> { [subscription.Id.Value] = "hooks.example.com" });
        }
    }

    private TestAccessGroups Groups => Factory.Services.GetRequiredService<TestAccessGroups>();

    private (Guid Alice, Guid Bob) CreateTeams()
    {
        var alice = Factory.CreateUser("alice", Role.Member);
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(alice, "team:a");
        Groups.Set(bob, "team:b");
        return (alice, bob);
    }

    private Task<ApiResponse> ActivityAs(Guid user)
    {
        SignInAs(user);
        return Query("list_activity", new { aggregateType = new[] { "GroupedNote" } });
    }

    private static List<string?> IdsOf(ApiResponse q) => Each(q, e => e.GetProperty("aggregateId").GetString());

    private static List<string?> TypesOf(ApiResponse q) => Each(q, e => e.GetProperty("aggregateType").GetString());

    private static List<string?> ChannelsOf(ApiResponse q) => Each(q, e => e.GetProperty("change").GetProperty("channel").GetString());

    private static List<string?> Each(ApiResponse q, Func<JsonElement, string?> value)
    {
        q.ShouldSucceed();
        return [.. q.Body.EnumerateArray().Select(value)];
    }

    private async Task<string> CreateGroupedNote(string group)
    {
        SignInAs(Factory.AdminId);
        var (p, e) = await PreviewAndExecute("fixture_create_grouped_note", new { text = "hello", group });
        e.ShouldSucceed();
        return IdFromChanges(p, "GroupedNote");
    }

    private async Task<string> CreateNote(string text)
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text });
        e.ShouldSucceed();
        return IdFromChanges(p);
    }
}
