using System.Net;
using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary>
/// get_history is generic over every aggregate, so it is tested on the Notes fixture: these tests survive
/// skill:remove-example. The Projects read-back lives in RenameProjectTests.
/// </summary>
public sealed class GetHistoryTests : ApiTestBase
{
    protected override void ConfigureServices(IServiceCollection services) => GroupedNoteFixture.Register(services);

    [Fact]
    [Covers("get_history", Case.HappyPath)]
    public async Task Query_EditedNote_ReturnsCreatedThenEdited()
    {
        var id = await CreateNote("hello");
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "edited" })).execute.ShouldSucceed();

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(2);
        q.Body[0].GetProperty("eventType").GetString().ShouldBe("note.created");
        q.Body[1].GetProperty("eventType").GetString().ShouldBe("note.edited");
        q.Body[1].GetProperty("payload").GetProperty("newText").GetString().ShouldBe("edited");
        q.Body[1].GetProperty("action").GetString().ShouldBe("fixture_edit_note");
        q.Body[1].GetProperty("channel").GetString().ShouldBe("http");
        q.Body[1].GetProperty("aggregateVersion").GetInt32().ShouldBe(2);
    }

    [Fact]
    [Covers("get_history", "history.unknown_aggregate_type")]
    public async Task Query_UnknownType_ReturnsUnknownAggregateType()
    {
        var q = await Query("get_history", new { aggregateType = "Invoice", aggregateId = Guid.NewGuid().ToString() });

        q.ShouldFailWith("history.unknown_aggregate_type", HttpStatusCode.BadRequest);
        q.Body.GetProperty("details").GetProperty("known").EnumerateArray().Select(k => k.GetString()).ShouldContain("Note");
    }

    [Fact]
    public async Task Query_EditedNote_ReturnsUserIdAndName()
    {
        var id = await CreateNote("hello");

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id });

        q.ShouldSucceed();
        q.Body[0].GetProperty("userId").GetGuid().ShouldBe(Factory.AdminId);
        q.Body[0].GetProperty("userName").GetString().ShouldBe(TestUsers.AdminName);
    }

    [Fact]
    public async Task Query_InProcessRow_ReturnsNullUser()
    {
        var run = await Factory.Services.GetRequiredService<ActionRunner>()
            .RunAsync("fixture_create_note", new { text = "imported" }, null, TestContext.Current.CancellationToken, Cause.Job("test"));
        var id = run.AsT0.Changes[0].Id;

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(1);
        q.Body[0].GetProperty("channel").GetString().ShouldBe("in_process");
        q.Body[0].GetProperty("userId").ValueKind.ShouldBe(JsonValueKind.Null);
        q.Body[0].GetProperty("userName").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [Covers("get_history", "auth.forbidden")]
    [InlineData("Note", "notes.read")]
    [InlineData("user", "users.read")]
    [InlineData("USER", "users.read")]
    public async Task Query_TypeCallerMayNotRead_ReturnsForbidden(string aggregateType, string permission)
    {
        SignInAs(Factory.CreateUser("victor", Role.Viewer));

        var q = await Query("get_history", new { aggregateType, aggregateId = Factory.AdminId.ToString() });

        q.ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
        q.Body.GetProperty("details").GetProperty("permission").GetString().ShouldBe(permission);
    }

    [Fact]
    public async Task Query_UnknownTypeAsViewer_ListsKnownTypes()
    {
        SignInAs(Factory.CreateUser("victor", Role.Viewer));

        var q = await Query("get_history", new { aggregateType = "Invoice", aggregateId = "x" });

        q.ShouldFailWith("history.unknown_aggregate_type", HttpStatusCode.BadRequest);
        q.Body.GetProperty("details").GetProperty("known").EnumerateArray().Select(k => k.GetString()).ShouldContain("User");
    }

    [Fact]
    [Covers("get_history", "validation.failed")]
    public async Task Query_LimitZero_ReturnsValidationFailed()
        => (await Query("get_history", new { aggregateType = "Note", aggregateId = Guid.NewGuid().ToString(), limit = 0 }))
            .ShouldHaveFieldError("limit", "history.limit_out_of_range");

    [Fact]
    public async Task Query_EmptyAggregateId_ReturnsValidationFailed()
        => (await Query("get_history", new { aggregateType = "Note", aggregateId = "" }))
            .ShouldHaveFieldError("aggregateId", "history.field_required");

    [Fact]
    public async Task Query_LowercaseType_MatchesNote()
    {
        var id = await CreateNote("hello");

        var q = await Query("get_history", new { aggregateType = "note", aggregateId = id });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Query_UppercaseGuid_MatchesRows()
    {
        var id = await CreateNote("hello");

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = Guid.Parse(id).ToString("B").ToUpperInvariant() });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Query_AfterIdPastEnd_ReturnsEmpty()
    {
        var id = await CreateNote("hello");
        var all = await Query("get_history", new { aggregateType = "Note", aggregateId = id });
        var last = all.Body[0].GetProperty("id").GetInt64();

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id, afterId = last });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Query_Limit1_ReturnsOnlyFirst()
    {
        var id = await CreateNote("hello");
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "edited" })).execute.ShouldSucceed();

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id, limit = 1 });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(1);
        q.Body[0].GetProperty("eventType").GetString().ShouldBe("note.created");
    }

    [Fact]
    public async Task Query_NewestFirstLimit1_ReturnsLatest()
    {
        var id = await CreateNote("hello");
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "edited" })).execute.ShouldSucceed();

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id, newestFirst = true, limit = 1 });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(1);
        q.Body[0].GetProperty("eventType").GetString().ShouldBe("note.edited");
    }

    [Fact]
    public async Task Query_NewestFirstBeforeId_ReturnsOlderPage()
    {
        var id = await CreateNote("hello");
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "edited" })).execute.ShouldSucceed();
        (await PreviewAndExecute("fixture_edit_note", new { noteId = id, text = "again" })).execute.ShouldSucceed();
        var first = await Query("get_history", new { aggregateType = "Note", aggregateId = id, newestFirst = true, limit = 1 });
        var newest = first.Body[0].GetProperty("id").GetInt64();

        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id, newestFirst = true, beforeId = newest });

        q.ShouldSucceed();
        q.Body.EnumerateArray().Select(e => e.GetProperty("eventType").GetString()).ShouldBe(["note.edited", "note.created"]);
    }

    [Fact]
    public async Task Query_NoRows_ReturnsEmpty()
    {
        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = Guid.NewGuid().ToString() });

        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    [Covers("get_history", "auth.record_forbidden")]
    public async Task Query_OtherGroupsRecord_ReturnsRecordForbidden()
    {
        var (alice, bob) = CreateTeams();
        var id = await CreateGroupedNote("team:a");

        (await HistoryAs(alice, id)).ShouldSucceed();
        (await HistoryAs(bob, id)).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Query_RecordMovedAway_FollowsNewestGroup()
    {
        var (alice, bob) = CreateTeams();
        var id = await CreateGroupedNote("team:a");
        (await PreviewAndExecute("fixture_move_grouped_note", new { noteId = id, group = "team:b" })).execute.ShouldSucceed();

        (await HistoryAs(alice, id)).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        var q = await HistoryAs(bob, id);
        q.ShouldSucceed();
        q.Body.GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Query_RecordSharedWithOtherGroup_ReadableByBoth()
    {
        var (alice, bob) = CreateTeams();
        var id = await CreateGroupedNote("team:a");
        (await PreviewAndExecute("fixture_share_grouped_note", new { noteId = id, group = "team:b" })).execute.ShouldSucceed();

        (await HistoryAs(alice, id)).ShouldSucceed();
        (await HistoryAs(bob, id)).ShouldSucceed();
    }

    [Fact]
    public async Task Query_DeletedGroupedRecord_StillChecksGroup()
    {
        var (alice, bob) = CreateTeams();
        var id = await CreateGroupedNote("team:a");
        (await PreviewAndExecute("fixture_delete_grouped_note", new { noteId = id })).execute.ShouldSucceed();

        (await HistoryAs(alice, id)).ShouldSucceed();
        (await HistoryAs(bob, id)).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Query_OtherGroupWithAfterId_StillRefused()
    {
        var (_, bob) = CreateTeams();
        var id = await CreateGroupedNote("team:a");
        SignInAs(bob);

        (await Query("get_history", new { aggregateType = "GroupedNote", aggregateId = id, afterId = 1_000_000 }))
            .ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await Query("get_history", new { aggregateType = "GroupedNote", aggregateId = id, beforeId = 0 }))
            .ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
    }

    /// <summary>A type that gets access groups later has older rows without one. Nobody knows whose they are.</summary>
    [Fact]
    public async Task Query_GroupedTypeRowWithoutGroup_IsForAdministratorsOnly()
    {
        var (alice, _) = CreateTeams();
        var id = Guid.NewGuid().ToString();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.History.Add(new HistoryEntry(
                "GroupedNote", id, 1, "grouped_note.created", 1, "{}", Factory.Time.GetUtcNow(), Guid.NewGuid(), "old", "http",
                null, null, null, null, accessGroups: null, previousAccessGroups: null));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        (await HistoryAs(alice, id)).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        (await HistoryAs(Factory.AdminId, id)).ShouldSucceed();
    }

    private (Guid Alice, Guid Bob) CreateTeams()
    {
        var alice = Factory.CreateUser("alice", Role.Member);
        var bob = Factory.CreateUser("bob", Role.Member);
        var groups = Factory.Services.GetRequiredService<TestAccessGroups>();
        groups.Set(alice, "team:a");
        groups.Set(bob, "team:b");
        return (alice, bob);
    }

    private Task<ApiResponse> HistoryAs(Guid user, string id)
    {
        SignInAs(user);
        return Query("get_history", new { aggregateType = "GroupedNote", aggregateId = id });
    }

    private async Task<string> CreateGroupedNote(string group)
    {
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
