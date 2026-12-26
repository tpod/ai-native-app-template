using System.Net;
using System.Text.Json;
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
        chain.Select(e => e.GetProperty("id").GetInt64()).ShouldBe(rows.Select(r => r.Id));
        chain[0].GetProperty("causationId").ValueKind.ShouldBe(JsonValueKind.Null);
        chain[1].GetProperty("causationId").GetInt64().ShouldBe(rows[0].Id);
        chain[2].GetProperty("causationId").GetInt64().ShouldBe(rows[1].Id);
        chain[1].GetProperty("hidden").GetBoolean().ShouldBeFalse();
        chain[1].GetProperty("aggregateType").GetString().ShouldBe("Note");
        chain[1].GetProperty("change").GetProperty("eventType").GetString().ShouldBe("note.edited");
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
    public async Task Query_ChainWithHiddenEntry_ShowsPlaceholder()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateGroupedNote(GroupedCopyHandler.Prefix + "team:b", "team:a");
        await DrainOutboxAsync();
        var rows = await Rows();

        SignInAs(bob);
        var chain = await Chain(new { correlationId = rows[0].CorrelationId });

        chain.Count.ShouldBe(2);
        var hidden = chain[0];
        hidden.GetProperty("hidden").GetBoolean().ShouldBeTrue();
        hidden.GetProperty("id").GetInt64().ShouldBe(rows[0].Id);
        hidden.GetProperty("aggregateType").ValueKind.ShouldBe(JsonValueKind.Null);
        hidden.GetProperty("aggregateId").ValueKind.ShouldBe(JsonValueKind.Null);
        hidden.GetProperty("change").ValueKind.ShouldBe(JsonValueKind.Null);
        chain[1].GetProperty("hidden").GetBoolean().ShouldBeFalse();
        chain[1].GetProperty("causationId").GetInt64().ShouldBe(rows[0].Id);
    }

    [Fact]
    public async Task Query_PageOfHiddenEntriesBeforeVisibleOnes_ReturnsPlaceholders()
    {
        var bob = Factory.CreateUser("bob", Role.Member);
        Groups.Set(bob, "team:b");
        await CreateGroupedNote(GroupedCopyHandler.Prefix + "team:b", "team:a");
        await DrainOutboxAsync();
        var rows = await Rows();

        SignInAs(bob);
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

        chain.Select(e => e.GetProperty("id").GetInt64()).ShouldBe(rows.Select(r => r.Id));
    }

    [Fact]
    public async Task Query_AfterId_ReturnsNextPage()
    {
        await CreateNote("chain 1");
        await DrainOutboxAsync();
        var rows = await Rows();

        var first = await Chain(new { correlationId = rows[0].CorrelationId, limit = 2 });
        var next = await Chain(new { correlationId = rows[0].CorrelationId, limit = 2, afterId = first[^1].GetProperty("id").GetInt64() });

        first.Count.ShouldBe(2);
        next.ShouldHaveSingleItem().GetProperty("id").GetInt64().ShouldBe(rows[2].Id);
    }

    private async Task CreateNote(string text) => (await PreviewAndExecute("fixture_create_note", new { text })).execute.ShouldSucceed();

    private async Task CreateGroupedNote(string text, string group)
    {
        SignInAs(Factory.AdminId);
        (await PreviewAndExecute("fixture_create_grouped_note", new { text, group })).execute.ShouldSucceed();
    }

    private async Task<List<JsonElement>> Chain(object input)
    {
        var q = await Query("get_history_chain", input);
        q.ShouldSucceed();
        return [.. q.Body.EnumerateArray()];
    }

    private async Task<List<HistoryEntry>> Rows()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking().OrderBy(h => h.Id).ToListAsync(Ct);
    }
}
