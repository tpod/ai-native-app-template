using System.Text.Json;
using AppTemplate.Api.Tests.Infrastructure;
using AppTemplate.Api.Tests.Scheduling;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary><c>chainPlanned</c>: a chain of one change still has something to show while a run is planned in it.</summary>
public sealed class ChainPlannedTests : ScheduleTestBase
{
    [Fact]
    public async Task Query_ChangePlannedARun_CountsIt()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });

        var entries = await HistoryOf(id);

        CountsOf(entries, "note.created").ShouldBe((1, 0));
        CountsOf(entries, "schedule.run_planned").ShouldBe((1, 1));
    }

    [Fact]
    public async Task Query_RunIsDone_CountsNothing()
    {
        var id = await PlanAndWait("stamp");
        (await RunScheduledAsync()).ShouldBe(1);

        CountsOf(await HistoryOf(id), "schedule.run_planned").ShouldBe((2, 0));
    }

    [Fact]
    public async Task Query_RunMovedByAnotherChain_CountsItThere()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        (await PreviewAndExecuteLater("move_scheduled_run", new { runId = (await OnlyRun()).Id, dueAt = Now.AddDays(5) })).execute.ShouldSucceed();

        var entries = await HistoryOf(id);

        CountsOf(entries, "schedule.run_planned").ShouldBe((1, 0));
        CountsOf(entries, "schedule.run_moved").ShouldBe((1, 1));
    }

    private static (int Changes, int Planned) CountsOf(List<JsonElement> entries, string eventType)
    {
        var entry = entries.Single(e => e.GetProperty("eventType").GetString() == eventType);
        return (entry.GetProperty("chainChanges").GetInt32(), entry.GetProperty("chainPlanned").GetInt32());
    }

    private async Task<List<JsonElement>> HistoryOf(string id)
    {
        var q = await Query("get_history", new { aggregateType = "Note", aggregateId = id });
        q.ShouldSucceed();
        return [.. q.Body.EnumerateArray()];
    }
}
