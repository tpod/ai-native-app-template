using System.Text.Json;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary><c>chainUnfinished</c>: a chain of one change still has something to show while a run or a handler of it is not done.</summary>
public sealed class ChainUnfinishedTests : ScheduleTestBase
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddEventHandler<FlakyNoteHandler>(ServiceLifetime.Singleton);
        services.AddEventPublisher<RecordingPublisher>(ServiceLifetime.Singleton);
    }

    [Fact]
    public async Task Query_ChangePlannedARun_CountsIt()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await DrainOutboxAsync();

        var entries = await HistoryOf(id);

        CountsOf(entries, "note.created").ShouldBe((1, 0));
        CountsOf(entries, "schedule.run_planned").ShouldBe((1, 1));
    }

    [Fact]
    public async Task Query_RunIsDone_CountsNothing()
    {
        var id = await PlanAndWait("stamp");
        (await RunScheduledAsync()).ShouldBe(1);
        await DrainOutboxAsync();

        CountsOf(await HistoryOf(id), "schedule.run_planned").ShouldBe((2, 0));
    }

    [Fact]
    public async Task Query_RunMovedByAnotherChain_CountsItThere()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        (await PreviewAndExecuteLater("move_scheduled_run", new { runId = (await OnlyRun()).Id, dueAt = Now.AddDays(5) })).execute.ShouldSucceed();
        await DrainOutboxAsync();

        var entries = await HistoryOf(id);

        CountsOf(entries, "schedule.run_planned").ShouldBe((1, 0));
        CountsOf(entries, "schedule.run_moved").ShouldBe((1, 1));
    }

    [Fact]
    public async Task Query_HandlersNotDone_CountsThemButNotThePublisher()
    {
        var id = await CreateNote();

        // The fixture's own recording handler, and the flaky one.
        CountsOf(await HistoryOf(id), "note.created").ShouldBe((1, 2));
    }

    [Fact]
    public async Task Query_HandlerGaveUp_StillCountsIt()
    {
        Factory.Services.GetRequiredService<FlakyNoteHandler>().FailCreated = true;
        var id = await CreateNote();
        for (var i = 0; i < 10; i++)
        {
            await DrainOutboxAsync();
            Factory.Time.Advance(TimeSpan.FromHours(1));
        }

        CountsOf(await HistoryOf(id), "note.created").ShouldBe((1, 1));
    }

    private static (int Changes, int Unfinished) CountsOf(List<JsonElement> entries, string eventType)
    {
        var entry = entries.Single(e => e.GetProperty("eventType").GetString() == eventType);
        return (entry.GetProperty("chainChanges").GetInt32(), entry.GetProperty("chainUnfinished").GetInt32());
    }

    private async Task<List<JsonElement>> HistoryOf(string id)
    {
        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id });
        q.ShouldSucceed();
        return [.. q.Body.EnumerateArray()];
    }
}
