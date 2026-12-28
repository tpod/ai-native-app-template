using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary>
/// get_history and list_activity say why each change happened, which change caused it and whose change started the
/// chain, without showing a record the reader may not see.
/// </summary>
public sealed class HistoryCauseTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestAccessGroups Groups => Factory.Services.GetRequiredService<TestAccessGroups>();

    protected override void ConfigureServices(IServiceCollection services)
    {
        GroupedNoteFixture.Register(services);
        SettingRuleNoteFixture.Register(services);
        services.AddEventHandler<ChainingNoteHandler>(ServiceLifetime.Singleton);
        services.AddEventHandler<GroupedCopyHandler>(ServiceLifetime.Singleton);
    }

    [Fact]
    public async Task Query_HandlerChange_ShowsCauseCausedByAndSetOffBy()
    {
        var alice = Factory.CreateUser("alice", Role.Admin);
        SignInAs(alice);
        var id = await CreateNote("chain 1");
        await DrainOutboxAsync();

        var entries = await HistoryOf("Note", id);

        var created = entries[0];
        var edited = entries[1];
        edited.GetProperty("correlationId").GetGuid().ShouldBe(created.GetProperty("correlationId").GetGuid());
        var cause = edited.GetProperty("cause");
        cause.GetProperty("kind").GetString().ShouldBe("event");
        cause.GetProperty("basis").GetString().ShouldBe("recorded");
        cause.GetProperty("name").GetString().ShouldBe("handler:note-chainer");
        var causedBy = edited.GetProperty("causedBy");
        causedBy.GetProperty("id").GetInt64().ShouldBe(created.GetProperty("id").GetInt64());
        causedBy.GetProperty("hidden").GetBoolean().ShouldBeFalse();
        causedBy.GetProperty("eventType").GetString().ShouldBe("note.created");
        causedBy.GetProperty("aggregateId").GetString().ShouldBe(id);
        edited.GetProperty("setOffBy").GetProperty("userName").GetString().ShouldBe("alice");
        created.GetProperty("cause").GetProperty("kind").GetString().ShouldBe("request");
        created.GetProperty("setOffBy").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_JobCause_BasisStated()
    {
        var run = await Factory.Services.GetRequiredService<ActionRunner>()
            .RunAsync("fixture_create_note", new { text = "imported" }, null, Ct, Cause.Job("nightly-import", "run-7"));
        var id = run.AsT0.Aggregates.ShouldHaveSingleItem().Id;

        var entry = (await HistoryOf("Note", id)).ShouldHaveSingleItem();

        var cause = entry.GetProperty("cause");
        cause.GetProperty("kind").GetString().ShouldBe("job");
        cause.GetProperty("basis").GetString().ShouldBe("stated");
        cause.GetProperty("name").GetString().ShouldBe("nightly-import");
        cause.GetProperty("reference").GetString().ShouldBe("run-7");
        entry.GetProperty("setOffBy").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task RunAsync_InScheduleScope_RecordsTheRunAndJoinsTheChain()
    {
        var id = await CreateNote("planned");
        var planned = (await HistoryOf("Note", id)).ShouldHaveSingleItem();
        planned.GetProperty("cause").GetProperty("dueAt").ValueKind.ShouldBe(JsonValueKind.Null);
        var runId = Guid.CreateVersion7();
        var dueAt = new DateTimeOffset(2026, 2, 1, 9, 0, 0, TimeSpan.Zero);

        using (CauseScope.Enter(Cause.Schedule("stamp-note", runId, planned.GetProperty("id").GetInt64(), dueAt)))
        {
            var run = await Factory.Services.GetRequiredService<ActionRunner>()
                .RunAsync("fixture_edit_note", new { noteId = id, text = "stamped" }, "Nobody stamped it", Ct);
            run.IsT0.ShouldBeTrue();
        }

        var entry = (await HistoryOf("Note", id))[1];
        var cause = entry.GetProperty("cause");
        cause.GetProperty("kind").GetString().ShouldBe("schedule");
        cause.GetProperty("basis").GetString().ShouldBe("recorded");
        cause.GetProperty("name").GetString().ShouldBe("stamp-note");
        cause.GetProperty("reference").GetString().ShouldBe(runId.ToString());
        cause.GetProperty("dueAt").GetDateTimeOffset().ShouldBe(dueAt);
        entry.GetProperty("causationId").GetInt64().ShouldBe(planned.GetProperty("id").GetInt64());
        entry.GetProperty("correlationId").GetGuid().ShouldBe(planned.GetProperty("correlationId").GetGuid());
        entry.GetProperty("setOffBy").GetProperty("userId").GetGuid().ShouldBe(Factory.AdminId);
    }

    [Fact]
    public async Task Query_ParentHiddenByPermission_ShowsStub()
    {
        var viewer = Factory.CreateUser("victor", Role.Viewer);
        Groups.Set(viewer, "team:a");
        await CreateNote(GroupedCopyHandler.Prefix + "team:a");
        await DrainOutboxAsync();
        var child = await ChildId();

        SignInAs(viewer);
        var entry = (await HistoryOf("GroupedNote", child)).ShouldHaveSingleItem();

        var causedBy = entry.GetProperty("causedBy");
        causedBy.GetProperty("hidden").GetBoolean().ShouldBeTrue();
        causedBy.GetProperty("eventType").ValueKind.ShouldBe(JsonValueKind.Null);
        causedBy.GetProperty("aggregateType").ValueKind.ShouldBe(JsonValueKind.Null);
        causedBy.GetProperty("aggregateId").ValueKind.ShouldBe(JsonValueKind.Null);
        entry.GetProperty("cause").GetProperty("name").GetString().ShouldBe("handler:grouped-copier");
        entry.GetProperty("setOffBy").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_ParentHiddenByAccessGroup_ShowsStub()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateGroupedNote(GroupedCopyHandler.Prefix + "team:b", "team:a");
        await DrainOutboxAsync();
        var child = await ChildId();

        SignInAs(bob);
        var entry = (await HistoryOf("GroupedNote", child)).ShouldHaveSingleItem();

        entry.GetProperty("causedBy").GetProperty("hidden").GetBoolean().ShouldBeTrue();
        entry.GetProperty("causedBy").GetProperty("eventType").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_SetOffByUserNotVisible_IsNull()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateGroupedNote(GroupedCopyHandler.Prefix + "team:b", "team:a");
        await DrainOutboxAsync();
        var child = await ChildId();

        SignInAs(bob);
        var entry = (await HistoryOf("GroupedNote", child)).ShouldHaveSingleItem();

        entry.GetProperty("setOffBy").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_SetOffByUserVisible_ShowsUser()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateGroupedNote(GroupedCopyHandler.Prefix + "team:b", "team:b");
        await DrainOutboxAsync();
        var child = await ChildId();

        SignInAs(bob);
        var entry = (await HistoryOf("GroupedNote", child)).ShouldHaveSingleItem();

        entry.GetProperty("causedBy").GetProperty("hidden").GetBoolean().ShouldBeFalse();
        entry.GetProperty("setOffBy").GetProperty("userId").GetGuid().ShouldBe(Factory.AdminId);
    }

    [Fact]
    public async Task Query_SettingsUsed_ShownWithSettingsRead()
    {
        var id = await CreateNote("short");
        (await PreviewAndExecute("fixture_sign_note_within_limit", new { noteId = id })).execute.ShouldSucceed();

        var entries = await HistoryOf("Note", id);

        entries[0].GetProperty("settingsUsed").GetArrayLength().ShouldBe(0);
        var used = entries[1].GetProperty("settingsUsed").EnumerateArray().ShouldHaveSingleItem();
        used.GetProperty("name").GetString().ShouldBe("test.limit");
        used.GetProperty("value").GetString().ShouldBe("10");
        used.GetProperty("level").GetString().ShouldBe("standard");
    }

    [Fact]
    public async Task Query_SettingsUsed_EmptyWithoutSettingsRead()
    {
        var id = await CreateNote("short");
        (await PreviewAndExecute("fixture_sign_note_within_limit", new { noteId = id })).execute.ShouldSucceed();
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.History.AsNoTracking().OrderBy(h => h.Id).ToListAsync(Ct);
        var reader = new CurrentUser(UserId.From(Guid.NewGuid()), new HashSet<Role>(), AppScopes.All);
        var ctx = new ActionContext(db, Factory.Time, null, Ct) { User = reader, Access = new RecordAccess(reader, null) };

        var entries = await HistoryEntryDtos.From(rows, ctx, scope.ServiceProvider.GetServices<IRecordNames>());

        rows.Count.ShouldBe(2);
        entries.ShouldAllBe(e => e.SettingsUsed.Count == 0);
    }

    [Fact]
    public async Task Query_OldRow_CauseNull()
    {
        var id = Guid.NewGuid().ToString();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.History.Add(new HistoryEntry(
                "Note", id, 1, "note.created", 1, "{}", Factory.Time.GetUtcNow(), Guid.NewGuid(), "old", "http",
                null, null, null, null, accessGroups: null, previousAccessGroups: null));
            await db.SaveChangesAsync(Ct);
        }

        var entry = (await HistoryOf("Note", id)).ShouldHaveSingleItem();

        entry.GetProperty("cause").ValueKind.ShouldBe(JsonValueKind.Null);
        entry.GetProperty("causedBy").ValueKind.ShouldBe(JsonValueKind.Null);
        entry.GetProperty("correlationId").ValueKind.ShouldBe(JsonValueKind.Null);
        entry.GetProperty("step").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Query_ChangeNothingFollowed_ChainChangesIsOne()
    {
        var id = await CreateNote("plain");

        var entry = (await HistoryOf("Note", id)).ShouldHaveSingleItem();

        entry.GetProperty("chainChanges").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Query_ThreeStepChain_EveryEntryCountsThree()
    {
        var id = await CreateNote("chain 1");
        await DrainOutboxAsync();

        var entries = await HistoryOf("Note", id);

        entries.Count.ShouldBe(3);
        entries.ShouldAllBe(e => e.GetProperty("chainChanges").GetInt32() == 3);
    }

    [Fact]
    public async Task Query_ChainWithChangeCallerMayNotSee_CountsIt()
    {
        var viewer = Factory.CreateUser("victor", Role.Viewer);
        Groups.Set(viewer, "team:a");
        await CreateNote(GroupedCopyHandler.Prefix + "team:a");
        await DrainOutboxAsync();
        var child = await ChildId();

        SignInAs(viewer);
        var entry = (await HistoryOf("GroupedNote", child)).ShouldHaveSingleItem();

        entry.GetProperty("causedBy").GetProperty("hidden").GetBoolean().ShouldBeTrue();
        entry.GetProperty("chainChanges").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Query_OldRow_ChainChangesIsOne()
    {
        var id = Guid.NewGuid().ToString();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.History.Add(new HistoryEntry(
                "Note", id, 1, "note.created", 1, "{}", Factory.Time.GetUtcNow(), Guid.NewGuid(), "old", "http",
                null, null, null, null, accessGroups: null, previousAccessGroups: null));
            await db.SaveChangesAsync(Ct);
        }

        var entry = (await HistoryOf("Note", id)).ShouldHaveSingleItem();

        entry.GetProperty("chainChanges").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task ListActivity_HandlerChange_CarriesCause()
    {
        await CreateNote("chain 1");
        await DrainOutboxAsync();

        var q = await Query("list_activity", new { aggregateType = new[] { "Note" } });

        q.ShouldSucceed();
        var kinds = q.Body.EnumerateArray().Select(e => e.GetProperty("change").GetProperty("cause").GetProperty("kind").GetString()).ToList();
        kinds.ShouldBe(["event", "event", "request"]);
    }

    private async Task<string> CreateNote(string text)
    {
        var (p, e) = await PreviewAndExecute("fixture_create_note", new { text });
        e.ShouldSucceed();
        return IdFromChanges(p);
    }

    private async Task CreateGroupedNote(string text, string group)
    {
        SignInAs(Factory.AdminId);
        (await PreviewAndExecute("fixture_create_grouped_note", new { text, group })).execute.ShouldSucceed();
    }

    private async Task<string> ChildId()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking()
            .Where(h => h.AggregateType == "GroupedNote" && h.CauseKind == Cause.KindEvent)
            .Select(h => h.AggregateId)
            .SingleAsync(Ct);
    }

    private async Task<List<JsonElement>> HistoryOf(string type, string id)
    {
        var q = await Query("get_history", new { aggregateType = type, aggregateId = id });
        q.ShouldSucceed();
        return [.. q.Body.EnumerateArray()];
    }
}
