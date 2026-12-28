using System.Net;
using AppTemplate.Api.Data;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.PostgresTests;

/// <summary>Several workers and people at the same planned run: locks, limits and tokens that only a real database has.</summary>
public sealed class ScheduledRunClaimTests(PostgresContainerFixture postgres) : ScheduledRunTestBase(postgres)
{
    [Fact]
    public async Task Claim_TwoWorkers_NeverTakeTheSameRun()
    {
        // Started and warm before there is work, or the first worker could finish everything alone.
        var second = WorkerOf(CreateSecondHost());
        (await second.DrainAsync(Ct)).ShouldBe(0);
        for (var i = 0; i < 40; i++)
        {
            await CreateNoteWithDueRun();
        }

        var claimed = await Task.WhenAll(WorkerOf(Host).DrainAsync(Ct), second.DrainAsync(Ct));

        claimed.Sum().ShouldBe(40);
        claimed.ShouldAllBe(c => c > 0);
        var runs = await RunsOf();
        runs.Count.ShouldBe(40);
        runs.ShouldAllBe(r => r.State == RunState.Done && r.Failures == 0);
        (await StampsOf()).ShouldBe(40);
    }

    [Fact]
    public async Task Claim_TwoWorkers_HoldTheGroupLimit()
    {
        for (var i = 0; i < 40; i++)
        {
            await CreateNoteWithDueRun("daily");
        }

        var claimed = await Task.WhenAll(WorkerOf(Host).DrainAsync(Ct), WorkerOf(CreateSecondHost()).DrainAsync(Ct));

        claimed.Sum().ShouldBe(5);
        (await StampsOf()).ShouldBe(5);
    }

    [Fact]
    public async Task Stop_Committed_NoWorkerStartsARunAfterwards()
    {
        for (var i = 0; i < 40; i++)
        {
            await CreateNoteWithDueRun();
        }

        var (status, preview) = await Preview("stop_schedule_group", new { group = "test" });
        status.ShouldBe(HttpStatusCode.OK, preview.ToString());
        var drains = Task.WhenAll(WorkerOf(Host).DrainAsync(Ct), WorkerOf(CreateSecondHost()).DrainAsync(Ct));
        await Execute("stop_schedule_group", new { group = "test" }, preview.GetProperty("previewToken").GetString());
        await using var db = NewContext();
        var stopped = await db.History.Where(h => h.EventType == "schedule_group.stopped").Select(h => h.Id).SingleAsync(Ct);
        await drains;

        // At most the run that each worker was executing when the stop was saved.
        (await db.History.CountAsync(h => h.EventType == "note.edited" && h.Id > stopped, Ct)).ShouldBeLessThanOrEqualTo(2);
        var runs = await RunsOf();
        runs.Count(r => r.State == RunState.Done).ShouldBe(await StampsOf());
        runs.Where(r => r.State != RunState.Done).ShouldAllBe(r => r.State == RunState.Planned && r.LeaseUntil == null && r.Failures == 0);
    }

    [Fact]
    public async Task CancelAgainstRun_ManyRounds_HasOneWinner()
    {
        var worker = WorkerOf(CreateSecondHost());
        List<RunState> outcomes = [];
        for (var round = 0; round < 20; round++)
        {
            var note = await CreateNoteWithDueRun();
            var runId = (await RunsOf(note)).ShouldHaveSingleItem().Id;
            var (status, preview) = await Preview("cancel_scheduled_run", new { runId });
            status.ShouldBe(HttpStatusCode.OK, preview.ToString());

            // The cancel starts a little later each round, so it meets the run at different points.
            var drain = worker.DrainAsync(Ct);
            await Task.Delay(round * 2, Ct);
            var cancel = Execute("cancel_scheduled_run", new { runId }, preview.GetProperty("previewToken").GetString());
            await Task.WhenAll(cancel, drain);

            var (cancelled, answer) = await cancel;
            var run = (await RunsOf(note)).ShouldHaveSingleItem();
            var stamps = await StampsOf(note);
            if (cancelled == HttpStatusCode.OK)
            {
                (run.State, stamps).ShouldBe((RunState.Cancelled, 0), $"Round {round}");
            }
            else
            {
                cancelled.ShouldBe(HttpStatusCode.Conflict, answer.ToString());
                (run.State, stamps).ShouldBe((RunState.Done, 1), $"Round {round}: {answer}");
            }

            outcomes.Add(run.State);
        }

        outcomes.Count.ShouldBe(20);
        TestContext.Current.TestOutputHelper?.WriteLine($"Cancelled {outcomes.Count(o => o == RunState.Cancelled)} of 20");
    }

    [Fact]
    public async Task PlanTwice_AtTheSameMoment_OneWinsAndTheOtherIsStale()
    {
        var note = await CreateNote("note");
        object[] inputs = [new { subjectId = note, text = "first" }, new { subjectId = note, text = "second" }];
        List<string?> tokens = [];
        foreach (var input in inputs)
        {
            var (status, preview) = await Preview("fixture_plan_note", input);
            status.ShouldBe(HttpStatusCode.OK, preview.ToString());
            tokens.Add(preview.GetProperty("previewToken").GetString());
        }

        var results = await Task.WhenAll(inputs.Select((input, i) => Execute("fixture_plan_note", input, tokens[i])));

        results.Count(r => r.Status == HttpStatusCode.OK).ShouldBe(1);
        results.Single(r => r.Status != HttpStatusCode.OK).Body.GetProperty("code").GetString().ShouldBe("preview.stale");
        (await RunsOf(note)).ShouldHaveSingleItem().State.ShouldBe(RunState.Planned);
    }

    [Fact]
    public async Task Run_WorkerStoppedBeforeTheSave_IsRecovered()
    {
        var note = await CreateNoteWithDueRun();
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Stop.Next(stopped);
        await Should.ThrowAsync<OperationCanceledException>(() => WorkerOf(Host).RunOnceAsync(stopped.Token));
        (await StampsOf(note)).ShouldBe(0);
        var other = WorkerOf(CreateSecondHost());
        (await other.DrainAsync(Ct)).ShouldBe(0, "the lease still holds");

        await using (var db = NewContext())
        {
            await db.ScheduledRuns.ExecuteUpdateAsync(s => s.SetProperty(r => r.LeaseUntil, DateTimeOffset.UtcNow.AddSeconds(-1)), Ct);
        }

        (await other.DrainAsync(Ct)).ShouldBe(1);

        var run = (await RunsOf(note)).ShouldHaveSingleItem();
        (run.State, run.Failures).ShouldBe((RunState.Done, 1));
        (await StampsOf(note)).ShouldBe(1);
    }
}
