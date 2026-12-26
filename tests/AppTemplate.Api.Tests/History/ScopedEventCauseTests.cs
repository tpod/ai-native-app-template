using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.History;

/// <summary>A handler that resolves the runner from its own DI scope still records the event that caused its change.</summary>
public sealed class ScopedEventCauseTests : ApiTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
        => services.AddEventHandler<ScopedChainingNoteHandler>();

    [Fact]
    public async Task Drain_ScopedHandler_SameCause()
    {
        (await PreviewAndExecute("fixture_create_note", new { text = "chain 1" })).execute.ShouldSucceed();

        await DrainOutboxAsync();

        using var scope = Factory.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<AppDbContext>().History.AsNoTracking().OrderBy(h => h.Id).ToListAsync(Ct);
        rows.Count.ShouldBe(2);
        rows[1].CauseKind.ShouldBe("event");
        rows[1].CauseName.ShouldBe("handler:note-chainer-scoped");
        rows[1].CausationId.ShouldBe(rows[0].Id);
        rows[1].CorrelationId.ShouldBe(rows[0].CorrelationId);
    }
}
