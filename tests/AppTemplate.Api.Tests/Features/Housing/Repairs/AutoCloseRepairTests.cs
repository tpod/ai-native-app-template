using System.Net;
using System.Text.Json;
using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Features.Housing.WorkOrders;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.Housing.Repairs;

/// <summary>A finished repair closes by itself when the tenant does not answer.</summary>
public sealed class AutoCloseRepairTests : WorkOrderTestBase
{
    // The end of Monday 19 January in London, two weeks after the work was done.
    private static readonly DateTimeOffset DueAt = new(2026, 1, 20, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task WorkDone_NoAnswer_ClosesAfter14Days()
    {
        var repairId = await ReportAndFinish();
        (await StatusAt(repairId, DueAt.AddMinutes(-1))).ShouldBe("work_done");

        (await StatusAt(repairId, DueAt)).ShouldBe("closed");

        var closed = (await HistoryOf(repairId)).Single(e => e.GetProperty("eventType").GetString() == "repair.closed");
        closed.GetProperty("reason").GetString().ShouldBe("Nobody said that the problem is still there");
        var cause = closed.GetProperty("cause");
        (cause.GetProperty("kind").GetString(), cause.GetProperty("name").GetString()).ShouldBe(("schedule", "close-unanswered-repair"));
        cause.GetProperty("dueAt").GetDateTimeOffset().ShouldBe(DueAt);
    }

    [Fact]
    public async Task WorkDone_ContractorCompletes_ChainReachesTheClosing()
    {
        var (repairId, workOrderId) = await ReportAndOrder();
        SignInAs(Rob);
        await Do("complete_work_order", new { workOrderId });
        await DrainOutboxAsync();
        SignInAs(Priya);
        var done = (await HistoryOf(repairId)).Single(e => e.GetProperty("eventType").GetString() == "repair.work_done");
        var correlationId = done.GetProperty("correlationId").GetGuid();

        var waiting = await Query("get_history_chain", new { correlationId });
        await StatusAt(repairId, DueAt);
        var chain = await Query("get_history_chain", new { correlationId });

        waiting.ShouldSucceed();
        var before = waiting.Body.GetProperty("status");
        (before.GetProperty("state").GetString(), before.GetProperty("nextAction").GetString()).ShouldBe(("waiting", "close_repair"));
        before.GetProperty("nextAt").GetDateTimeOffset().ShouldBe(DueAt);
        chain.ShouldSucceed();
        var after = chain.Body.GetProperty("status");
        (after.GetProperty("state").GetString(), after.GetProperty("changes").GetInt32(), after.GetProperty("records").GetInt32()).ShouldBe(("finished", 3, 2));
        var text = chain.Body.GetRawText();
        string[] steps = ["work_order.completed", "repair.work_done", "schedule.run_planned", "repair.closed"];
        steps.Select(s => text.IndexOf($"\"{s}\"", StringComparison.Ordinal)).ShouldBeInOrder();
        text.ShouldContain("work_order.completed");
    }

    [Fact]
    public async Task WorkDone_DeliveredTwice_KeepsTheDate()
    {
        var repairId = await ReportAndFinish();
        Factory.Time.Advance(TimeSpan.FromDays(1));

        (await Preview("record_work_done", new { repairId })).Body.GetProperty("changes").GetArrayLength().ShouldBe(0);

        (await Runs()).ShouldHaveSingleItem().DueAt.ShouldBe(DueAt);
    }

    [Fact]
    public async Task Reopen_CancelsAndFinishingAgainPlansAnew()
    {
        var repairId = await ReportAndFinish();
        await Do("reopen_repair", new { repairId });
        (await StatusAt(repairId, DueAt)).ShouldBe("assessed");

        await Do("record_work_done", new { repairId });

        var runs = await Runs();
        runs.Select(r => r.State).ShouldBe([RunState.Cancelled, RunState.Planned]);
        runs[1].DueAt.ShouldBe(DueAt.AddDays(15));
    }

    [Fact]
    public async Task Close_ByHand_CancelsTheRun()
    {
        var repairId = await ReportAndFinish();

        await Do("close_repair", new { repairId });

        (await Runs()).ShouldHaveSingleItem().State.ShouldBe(RunState.Cancelled);
        Factory.Time.SetUtcNow(DueAt);
        (await RunScheduledAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Run_HazardWithoutInvestigation_NeedsAttention()
    {
        var repairId = await ReportAndFinish("possible_hazard");

        (await StatusAt(repairId, DueAt)).ShouldBe("work_done");

        var list = await Query("list_scheduled_runs", new { state = new[] { "needs_attention" } });
        list.ShouldSucceed();
        var run = ItemsOf(list).ShouldHaveSingleItem();
        run.GetProperty("subjectId").GetGuid().ShouldBe(repairId);
        run.GetProperty("lastErrorCode").GetString().ShouldBe("rule.blocked");
        run.GetProperty("canManage").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task WorkDone_BuildingHasItsOwnPeriod_UsesIt()
    {
        await Do("change_setting", new { name = "repair.auto_close_days", value = "7", level = "building", scopeId = BuildingId });

        await ReportAndFinish();

        var run = (await Runs()).ShouldHaveSingleItem();
        (run.DueAt, run.DueRule).ShouldBe((DueAt.AddDays(-7), "7 days after the work was done"));
    }

    [Fact]
    public async Task Reopen_ByTenant_PreviewHidesTheInput()
    {
        var repairId = await ReportAndFinish();
        SignInAs(Tom);

        var p = await Preview("reopen_repair", new { repairId });

        p.ShouldSucceed();
        p.Body.GetProperty("changes").EnumerateArray().Where(c => c.GetProperty("entity").GetString() == "ScheduledRun")
            .Select(c => c.GetProperty("field").GetString()).ShouldBe(["state"]);
        (await Query("list_scheduled_runs", new { })).ShouldFailWith("auth.forbidden", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task WorkDone_Preview_WithholdsTheInput()
    {
        var repairId = await ReportAndAssess();

        var p = await Preview("record_work_done", new { repairId });

        p.Body.GetProperty("changes").EnumerateArray().Single(c => c.GetProperty("entity").GetString() == "ScheduledRun" && c.GetProperty("field").GetString() == "input")
            .GetProperty("after").GetString().ShouldBe("withheld");
    }

    [Fact]
    public async Task Cancel_OfficerWhoOnlyLivesThere_IsForbidden()
    {
        var repairId = await ReportAsOfficerOfNoBuilding();
        SignInAs(Priya);
        await Assess(repairId, "routine");
        await Do("record_work_done", new { repairId });
        var runId = (await Runs()).ShouldHaveSingleItem().Id;

        SignInAs(await UserNamed("oscar"));

        ItemsOf(await Query("list_scheduled_runs", new { })).ShouldHaveSingleItem().GetProperty("canManage").GetBoolean().ShouldBeFalse();
        (await Preview("cancel_scheduled_run", new { runId })).ShouldFailWith("auth.record_forbidden", HttpStatusCode.Forbidden);
        SignInAs(Priya);
        (await Preview("cancel_scheduled_run", new { runId })).ShouldSucceed();
    }

    /// <summary>Moves the clock, runs what is due and reads the status as priya.</summary>
    private async Task<string?> StatusAt(Guid repairId, DateTimeOffset moment)
    {
        Factory.Time.SetUtcNow(moment);
        await RunScheduledAsync();
        return (await GetRepair(repairId)).GetProperty("status").GetString();
    }

    private async Task<List<JsonElement>> HistoryOf(Guid repairId)
    {
        var history = await Query("get_history", new { aggregateType = "Repair", aggregateId = repairId });
        history.ShouldSucceed();
        return [.. history.Body.EnumerateArray()];
    }

    private Task<List<ScheduledRun>> Runs() => Read(db => db.ScheduledRuns.AsNoTracking().OrderBy(r => r.Id).ToListAsync(TestContext.Current.CancellationToken));

    private async Task<Guid> UserNamed(string name)
        => (await Read(db => db.Users.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken))).Single(u => u.Name.Value == name).Id.Value;

    private async Task<T> Read<T>(Func<AppDbContext, Task<T>> read)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
