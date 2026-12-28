using System.Net;
using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary>get_history_chain returns every change of one chain of causes, across records, without revealing hidden ones.</summary>
public sealed class GetHistoryChainTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestAccessGroups Groups => Factory.Services.GetRequiredService<TestAccessGroups>();

    protected override void ConfigureServices(IServiceCollection services)
    {
        GroupedNoteFixture.Register(services);
        services.Configure<ActionRegistryOptions>(o => o.Types.AddRange(MultiNoteFixtures.Types));
        services.AddEventHandler<ChainingNoteHandler>(ServiceLifetime.Singleton);
        services.AddEventHandler<GroupedCopyHandler>(ServiceLifetime.Singleton);
    }

    [Fact]
    [Covers("get_history_chain", Case.HappyPath)]
    public async Task Query_ThreeStepChain_ReturnsAllOldestFirst()
    {
        await CreateNote("chain 1");
        await DrainOutboxAsync();
        var rows = await Rows();

        var chain = await Chain(new { correlationId = rows[0].CorrelationId });

        chain.Count.ShouldBe(3);
        chain.Select(IdOf).ShouldBe(rows.Select(r => r.Id));
        chain.Select(c => c.GetProperty("executionId").GetGuid()).ShouldBe(rows.Select(r => r.ExecutionId));
        chain[0].GetProperty("causedBy").ValueKind.ShouldBe(JsonValueKind.Null);
        chain[1].GetProperty("causedBy").GetGuid().ShouldBe(rows[0].ExecutionId);
        chain[2].GetProperty("causedBy").GetGuid().ShouldBe(rows[1].ExecutionId);
        chain[1].GetProperty("hidden").GetBoolean().ShouldBeFalse();
        chain[1].GetProperty("hiddenEntries").GetInt32().ShouldBe(0);
        var entry = chain[1].GetProperty("entries").EnumerateArray().ShouldHaveSingleItem();
        entry.GetProperty("aggregateType").GetString().ShouldBe("Note");
        entry.GetProperty("aggregateId").GetString().ShouldBe(rows[1].AggregateId);
        entry.GetProperty("change").GetProperty("eventType").GetString().ShouldBe("note.edited");
    }

    [Fact]
    [Covers("get_history_chain", "validation.failed")]
    public async Task Query_LimitTooLarge_ReturnsFieldError()
    {
        var q = await Query("get_history_chain", new { correlationId = Guid.NewGuid(), limit = 201 });

        q.ShouldFailWith("validation.failed", HttpStatusCode.UnprocessableEntity);
        q.ShouldHaveFieldError("limit", "history.limit_out_of_range");
    }

    [Fact]
    public async Task Query_ExecuteWithTwoEvents_IsOneChange()
    {
        await CreateNote("one");
        var created = (await Rows()).ShouldHaveSingleItem();
        await EditTwice(created.AggregateId, "two");
        var rows = await Rows(created.Id);

        var change = (await Chain(new { correlationId = rows[0].CorrelationId })).ShouldHaveSingleItem();

        rows.Count.ShouldBe(2);
        IdOf(change).ShouldBe(rows[0].Id);
        change.GetProperty("entries").EnumerateArray().Select(e => IdOf(e.GetProperty("change"))).ShouldBe(rows.Select(r => r.Id));
    }

    [Fact]
    public async Task Query_CausedByTheSecondEntryOfItsParent_NamesTheExecute()
    {
        await CreateNote("one");
        var created = (await Rows()).ShouldHaveSingleItem();
        await EditTwice(created.AggregateId, ChainingNoteHandler.ChainedText);
        await DrainOutboxAsync();
        var rows = await Rows(created.Id);

        var chain = await Chain(new { correlationId = rows[0].CorrelationId });

        rows[2].CausationId.ShouldBe(rows[1].Id);
        chain.Count.ShouldBe(2);
        chain[1].GetProperty("causedBy").GetGuid().ShouldBe(rows[0].ExecutionId);
    }

    [Fact]
    public async Task Query_ChainWithHiddenEntry_ShowsPlaceholder()
    {
        var rows = await ChainThatBobSeesTheEndOf();

        var chain = await Chain(new { correlationId = rows[0].CorrelationId });

        chain.Count.ShouldBe(2);
        var hidden = chain[0];
        hidden.GetProperty("hidden").GetBoolean().ShouldBeTrue();
        hidden.GetProperty("hiddenEntries").GetInt32().ShouldBe(1);
        hidden.GetProperty("entries").GetArrayLength().ShouldBe(0);
        IdOf(hidden).ShouldBe(rows[0].Id);
        hidden.GetRawText().ShouldNotContain(rows[0].AggregateId);
        chain[1].GetProperty("hidden").GetBoolean().ShouldBeFalse();
        chain[1].GetProperty("causedBy").GetGuid().ShouldBe(rows[0].ExecutionId);
    }

    [Fact]
    public async Task Query_ExecuteWithAHiddenRecord_ShowsTheOther()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateNote("one");
        await CreateNote("two");
        await CreateGroupedNote("plain", "team:b");
        var before = await Rows();
        (await PreviewAndExecute("fixture_edit_two_notes", new { noteId = before[0].AggregateId, otherNoteId = before[1].AggregateId, text = "both" }))
            .execute.ShouldSucceed();
        var rows = await Rows(before[^1].Id);
        rows.Count.ShouldBe(2);
        using (var scope = Factory.Services.CreateScope())
        {
            // Test setup: the second record of the execute is one that Bob may see.
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.Where(h => h.Id == rows[1].Id)
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.AggregateType, "GroupedNote").SetProperty(h => h.AggregateId, before[2].AggregateId)
                    .SetProperty(h => h.AccessGroups, "team:b"), Ct);
        }

        SignInAs(bob);
        var change = (await Chain(new { correlationId = rows[0].CorrelationId })).ShouldHaveSingleItem();

        IdOf(change).ShouldBe(rows[0].Id);
        change.GetProperty("hidden").GetBoolean().ShouldBeFalse();
        change.GetProperty("hiddenEntries").GetInt32().ShouldBe(1);
        change.GetProperty("entries").EnumerateArray().ShouldHaveSingleItem().GetProperty("aggregateId").GetString().ShouldBe(before[2].AggregateId);
        change.GetRawText().ShouldNotContain(rows[0].AggregateId);
    }

    [Fact]
    public async Task Query_PageOfHiddenEntriesBeforeVisibleOnes_ReturnsPlaceholders()
    {
        var rows = await ChainThatBobSeesTheEndOf();

        var first = await Chain(new { correlationId = rows[0].CorrelationId, limit = 1 });

        // A full page, so a reader knows to ask for the next one.
        first.ShouldHaveSingleItem().GetProperty("hidden").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Query_ChainCallerCannotSee_ReturnsEmpty()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateGroupedNote("plain", "team:a");
        var rows = await Rows();

        SignInAs(bob);
        var chain = await Chain(new { correlationId = rows[0].CorrelationId });

        chain.ShouldBeEmpty();
    }

    [Fact]
    public async Task Query_UnknownCorrelation_ReturnsEmpty()
    {
        (await Chain(new { correlationId = Guid.NewGuid() })).ShouldBeEmpty();
    }

    [Fact]
    public async Task Query_ChainStartingAtOldRow_IncludesIt()
    {
        await CreateNote("chain 1");
        using (var scope = Factory.Services.CreateScope())
        {
            // Test setup: the first row looks like one written before causes were recorded.
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().History
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.CorrelationId, (Guid?)null).SetProperty(h => h.CauseKind, (string?)null), Ct);
        }

        await DrainOutboxAsync();
        var rows = await Rows();

        var chain = await Chain(new { correlationId = rows[0].ExecutionId });

        chain.Select(IdOf).ShouldBe(rows.Select(r => r.Id));
    }

    [Fact]
    public async Task Query_AfterId_ReturnsNextPage()
    {
        await CreateNote("chain 1");
        await DrainOutboxAsync();
        var rows = await Rows();

        var first = await Chain(new { correlationId = rows[0].CorrelationId, limit = 2 });
        var next = await Chain(new { correlationId = rows[0].CorrelationId, limit = 2, afterId = IdOf(first[^1]) });

        first.Count.ShouldBe(2);
        IdOf(next.ShouldHaveSingleItem()).ShouldBe(rows[2].Id);
    }

    [Fact]
    public async Task Query_LimitOne_ReturnsAWholeChange()
    {
        await CreateNote("one");
        var created = (await Rows()).ShouldHaveSingleItem();
        await EditTwice(created.AggregateId, ChainingNoteHandler.ChainedText);
        await DrainOutboxAsync();
        var rows = await Rows(created.Id);

        var first = (await Chain(new { correlationId = rows[0].CorrelationId, limit = 1 })).ShouldHaveSingleItem();
        var next = (await Chain(new { correlationId = rows[0].CorrelationId, limit = 1, afterId = IdOf(first) })).ShouldHaveSingleItem();

        first.GetProperty("entries").GetArrayLength().ShouldBe(2);
        IdOf(next).ShouldBe(rows[2].Id);
    }

    [Fact]
    public async Task Status_CoversTheWholeChainOnEveryPage()
    {
        await CreateNote("chain 1");
        Factory.Time.Advance(TimeSpan.FromMinutes(1));
        await DrainOutboxAsync();
        var rows = await Rows();
        rows.Count.ShouldBe(3);
        rows[2].OccurredAt.ShouldBeGreaterThan(rows[0].OccurredAt);

        foreach (var afterId in new long?[] { null, rows[0].Id, rows[2].Id })
        {
            var status = await Status(new { correlationId = rows[0].CorrelationId, limit = 1, afterId });

            status.GetProperty("state").GetString().ShouldBe("finished");
            status.GetProperty("openSteps").GetInt32().ShouldBe(0);
            status.GetProperty("changes").GetInt32().ShouldBe(3);
            status.GetProperty("hiddenChanges").GetInt32().ShouldBe(0);
            status.GetProperty("records").GetInt32().ShouldBe(1);
            status.GetProperty("startedAt").GetDateTimeOffset().ShouldBe(rows[0].OccurredAt);
            status.GetProperty("lastChangeAt").GetDateTimeOffset().ShouldBe(rows[2].OccurredAt);
        }
    }

    [Fact]
    public async Task Status_HandlerNotDelivered_IsWorking()
    {
        await CreateNote("chain 1");
        var row = (await Rows()).ShouldHaveSingleItem();

        (await Status(new { correlationId = row.CorrelationId })).GetProperty("state").GetString().ShouldBe("working");
    }

    [Fact]
    public async Task Status_CountsHiddenChanges()
    {
        var rows = await ChainThatBobSeesTheEndOf();

        var status = await Status(new { correlationId = rows[0].CorrelationId });

        status.GetProperty("changes").GetInt32().ShouldBe(2);
        status.GetProperty("hiddenChanges").GetInt32().ShouldBe(1);
        status.GetProperty("records").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Status_ChainCallerCannotSee_IsNull()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        await CreateGroupedNote("plain", "team:a");
        var rows = await Rows();

        SignInAs(bob);

        (await Status(new { correlationId = rows[0].CorrelationId })).ValueKind.ShouldBe(JsonValueKind.Null);
        (await Status(new { correlationId = Guid.NewGuid() })).ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static long IdOf(JsonElement item) => item.GetProperty("id").GetInt64();

    private async Task CreateNote(string text) => (await PreviewAndExecute("fixture_create_note", new { text })).execute.ShouldSucceed();

    /// <summary>One execute with two events: a draft, then <paramref name="text"/>.</summary>
    private async Task EditTwice(string noteId, string text)
        => (await PreviewAndExecute("fixture_edit_note_twice", new { noteId, text })).execute.ShouldSucceed();

    private async Task CreateGroupedNote(string text, string group)
    {
        SignInAs(Factory.AdminId);
        (await PreviewAndExecute("fixture_create_grouped_note", new { text, group })).execute.ShouldSucceed();
    }

    /// <summary>A chain of two changes. Bob, who is signed in after this, may see only the second.</summary>
    private async Task<List<HistoryEntry>> ChainThatBobSeesTheEndOf()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateGroupedNote(GroupedCopyHandler.Prefix + "team:b", "team:a");
        await DrainOutboxAsync();
        SignInAs(bob);
        return await Rows();
    }

    private async Task<JsonElement> Status(object input)
    {
        var q = await Query("get_history_chain", input);
        q.ShouldSucceed();
        return q.Body.GetProperty("status");
    }

    private async Task<List<JsonElement>> Chain(object input)
    {
        var q = await Query("get_history_chain", input);
        q.ShouldSucceed();
        return [.. q.Body.GetProperty("changes").EnumerateArray()];
    }

    private async Task<List<HistoryEntry>> Rows(long afterId = 0)
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking()
            .Where(h => h.Id > afterId).OrderBy(h => h.Id).ToListAsync(Ct);
    }
}
