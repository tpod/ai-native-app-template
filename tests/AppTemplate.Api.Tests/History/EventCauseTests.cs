using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.History;

/// <summary>A change made by an event handler points to the event that caused it and joins that event's chain.</summary>
public sealed class EventCauseTests : ApiTestBase
{
    private const string ChainerKey = "handler:note-chainer";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ChainingNoteHandler Chainer => Factory.Services.GetRequiredService<ChainingNoteHandler>();

    protected override void ConfigureServices(IServiceCollection services)
        => services.AddEventHandler<ChainingNoteHandler>(ServiceLifetime.Singleton);

    [Fact]
    public async Task Drain_HandlerRunsAction_PointsToCausingRow()
    {
        await CreateNote("chain 1");

        await DrainOutboxAsync();

        var rows = await Rows();
        var created = rows.Single(r => r.EventType == "note.created");
        var edited = rows.Single(r => r.EventType == "note.edited");
        edited.CauseKind.ShouldBe("event");
        edited.CauseName.ShouldBe(ChainerKey);
        edited.CausationId.ShouldBe(created.Id);
        edited.CorrelationId.ShouldBe(created.CorrelationId);
    }

    [Fact]
    public async Task Drain_ThreeSteps_KeepOneCorrelation()
    {
        await CreateNote("chain 1");

        await DrainOutboxAsync();

        var rows = await Rows();
        rows.Count.ShouldBe(3);
        rows.Select(r => r.EventType).ShouldBe(["note.created", "note.edited", "note.locked"]);
        rows.Select(r => r.CorrelationId).Distinct().ShouldHaveSingleItem().ShouldBe(rows[0].ExecutionId);
        rows[1].CausationId.ShouldBe(rows[0].Id);
        rows[2].CausationId.ShouldBe(rows[1].Id);
    }

    [Fact]
    public async Task Drain_TwoUnrelatedCreates_DifferentCorrelations()
    {
        await CreateNote("plain 1");
        await CreateNote("plain 2");

        await DrainOutboxAsync();

        var rows = await Rows();
        rows.Count.ShouldBe(2);
        rows[0].CorrelationId.ShouldNotBe(rows[1].CorrelationId);
    }

    [Fact]
    public async Task Drain_RetriedHandler_SecondChangeHasSameCause()
    {
        Chainer.Numbered = true;
        Chainer.FailAfterRun = 1;
        await CreateNote("chain 1");

        await DrainOutboxAsync();
        Factory.Time.Advance(TimeSpan.FromSeconds(10));
        await DrainOutboxAsync();

        var rows = await Rows();
        var edits = rows.Where(r => r.EventType == "note.edited").ToList();
        edits.Count.ShouldBe(2);
        edits[0].CausationId.ShouldBe(rows[0].Id);
        edits[1].CausationId.ShouldBe(rows[0].Id);
        edits[1].CorrelationId.ShouldBe(edits[0].CorrelationId);
    }

    [Fact]
    public async Task Drain_ParentIsOldRow_UsesItsExecutionId()
    {
        await CreateNote("chain 1");
        using (var scope = Factory.Services.CreateScope())
        {
            // Test setup: make the create row look like one written before causes were recorded.
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().History
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.CorrelationId, (Guid?)null).SetProperty(h => h.CauseKind, (string?)null), Ct);
        }

        await DrainOutboxAsync();

        var rows = await Rows();
        rows[1].CausationId.ShouldBe(rows[0].Id);
        rows[1].CorrelationId.ShouldBe(rows[0].ExecutionId);
    }

    [Fact]
    public async Task Drain_AdminCreate_HandlerChangeHasNoUser()
    {
        await CreateNote("chain 1");

        await DrainOutboxAsync();

        var rows = await Rows();
        rows[0].UserId.ShouldNotBeNull();
        rows[1].UserId.ShouldBeNull();
        rows[1].Channel.ShouldBe("in_process");
    }

    [Fact]
    public async Task RunAsync_StatedCauseInsideDelivery_Throws()
    {
        Chainer.PassCause = true;
        await CreateNote("chain 1");

        await DrainOutboxAsync();

        Chainer.Thrown.ShouldNotBeNull().Message.ShouldContain("inside an event handler");
        (await Rows()).ShouldHaveSingleItem();
        var delivery = await Delivery();
        delivery.LastError.ShouldNotBeNull().ShouldContain(nameof(InvalidOperationException));
    }

    [Fact]
    public async Task RunAsync_InsideDeliveryViaTaskRun_KeepsEventCause()
    {
        Chainer.ViaTaskRun = true;
        await CreateNote("chain 1");

        await DrainOutboxAsync();

        var rows = await Rows();
        rows[1].CauseKind.ShouldBe("event");
        rows[1].CausationId.ShouldBe(rows[0].Id);
    }

    [Fact]
    public async Task RunAsync_TaskStartedInDeliveryRunsAfterIt_Throws()
    {
        Chainer.Defer = true;
        await CreateNote("chain 1");
        await DrainOutboxAsync();

        Chainer.Gate.SetResult();

        var thrown = await Should.ThrowAsync<InvalidOperationException>(Chainer.Deferred.ShouldNotBeNull());

        thrown.Message.ShouldContain("needs a cause");
        (await Rows()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task CauseScope_ParallelScopes_EachSeesOwnCause()
    {
        var bothEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = 0;

        async Task<string?> ReadOwn(Cause cause)
        {
            using (CauseScope.Enter(cause))
            {
                if (Interlocked.Increment(ref entered) == 2)
                {
                    bothEntered.SetResult();
                }

                await bothEntered.Task;
                return CauseScope.Current?.Name;
            }
        }

        var names = await Task.WhenAll(
            Task.Run(() => ReadOwn(Cause.Event("handler:a", 1)), Ct),
            Task.Run(() => ReadOwn(Cause.Event("handler:b", 2)), Ct));

        names.ShouldBe(["handler:a", "handler:b"]);
        CauseScope.Current.ShouldBeNull();
    }

    [Fact]
    public async Task Execute_DeliveryEndedWhileCallRan_ThrowsAndSavesNothing()
    {
        await CreateNote("plain 1");
        var parent = (await Rows()).ShouldHaveSingleItem();
        ActionCaller caller;
        using (CauseScope.Enter(Cause.Event("note-chainer", parent.Id)))
        {
            // The call starts inside the delivery, and the delivery ends before it saves.
            caller = ActionRunner.CallerOf("fixture_create_note", null, null);
        }

        var pipeline = Factory.Services.GetRequiredService<ActionPipeline>();
        var action = Factory.Services.GetRequiredService<ActionRegistry>().Find("fixture_create_note")!;
        var preview = await pipeline.PreviewAsync(action, JsonSerializer.SerializeToElement(new { text = "late" }), caller, Ct);
        var token = preview.AsT0.PreviewToken;
        var body = JsonSerializer.SerializeToElement(new { text = "late", previewToken = token });

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() => pipeline.ExecuteAsync(action, body, caller, Ct));

        thrown.Message.ShouldContain("delivery");
        (await Rows()).ShouldHaveSingleItem();
    }

    private async Task CreateNote(string text) =>(await PreviewAndExecute("fixture_create_note", new { text })).execute.ShouldSucceed();

    private async Task<List<HistoryEntry>> Rows()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking().OrderBy(h => h.Id).ToListAsync(Ct);
    }

    private async Task<OutboxDelivery> Delivery()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().OutboxDeliveries.AsNoTracking()
            .SingleAsync(d => d.Subscriber == ChainerKey, Ct);
    }
}
