using AppTemplate.Api.Data;
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>What a pause of a record does to the dates of its runs.</summary>
public sealed class PauseTests : ScheduleTestBase
{
    private readonly BeforeNextSave _otherWriter = new();

    protected override ApiFactory CreateFactory()
    {
        var factory = base.CreateFactory();
        factory.Interceptors.Add(_otherWriter);
        return factory;
    }

    [Fact]
    public async Task Resume_MoveDate_KeepsTheTimeLeft()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2027, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var id = await CreateNote();
        await Plan(new { subjectId = id, due = "at", at = "2027-03-20T12:00:00Z", onPause = "move_date" });
        Factory.Time.SetUtcNow(new DateTimeOffset(2027, 3, 10, 12, 0, 0, TimeSpan.Zero));
        await Pause(id);
        Factory.Time.SetUtcNow(new DateTimeOffset(2027, 3, 30, 12, 0, 0, TimeSpan.Zero));

        await Resume(id);

        var run = await OnlyRun();
        var expected = new DateTimeOffset(2027, 4, 9, 12, 0, 0, TimeSpan.Zero);
        (run.State, run.DueAt, run.ReadyAt, run.PausedAt).ShouldBe((RunState.Planned, expected, expected, null));
        run.DueRule.ShouldBe("a chosen moment, not counting the time it was paused");
    }

    [Fact]
    public async Task Resume_KeepDate_KeepsTheDate()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, purpose = "soon", afterHours = 24 });
        await Plan(new { subjectId = id, purpose = "late", afterHours = 240 });
        var dates = (await Runs()).ConvertAll(r => r.DueAt);
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(5));

        await Resume(id);

        var runs = await Runs();
        runs.ConvertAll(r => r.DueAt).ShouldBe(dates);
        runs.ShouldAllBe(r => r.State == RunState.Planned && r.DueRule.EndsWith("after saving"));
        (await RunScheduledAsync()).ShouldBe(1);
        (await Runs()).Select(r => r.State).ShouldBe([RunState.Done, RunState.Planned]);
    }

    [Theory]
    [InlineData("move_date")]
    [InlineData("keep_date")]
    public async Task Resume_OverdueWhenPaused_IsDueAtOnce(string onPause)
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, onPause });
        var date = (await OnlyRun()).DueAt;
        Factory.Time.Advance(TimeSpan.FromDays(2));
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(7));

        await Resume(id);

        (await OnlyRun()).DueAt.ShouldBe(date);
        (await RunScheduledAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Pause_ThenDue_DoesNotRun()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(2));

        (await RunScheduledAsync()).ShouldBe(0);

        (await OnlyRun()).State.ShouldBe(RunState.Paused);
        var listed = (await Query("list_scheduled_runs", new { state = new[] { "paused" }, due = new[] { "none" } })).Body.GetProperty("items");
        listed.GetArrayLength().ShouldBe(1);
        listed[0].GetProperty("pausedAt").GetDateTimeOffset().ShouldBe(Now.AddDays(-2));
    }

    [Fact]
    public async Task Plan_WhilePaused_IsPausedAndGetsItsFullWait()
    {
        var id = await CreateNote();
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(5));
        await Plan(new { subjectId = id, afterHours = 240, onPause = "move_date" });
        (await OnlyRun()).State.ShouldBe(RunState.Paused);
        Factory.Time.Advance(TimeSpan.FromDays(3));

        await Resume(id);

        var run = await OnlyRun();
        (run.State, run.DueAt).ShouldBe((RunState.Planned, Now.AddDays(10)));
    }

    [Fact]
    public async Task PlanAgain_WhilePaused_StaysPausedWithTheNewDate()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, onPause = "move_date" });
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(5));

        await Plan(new { subjectId = id, afterHours = 48, onPause = "move_date" });

        var run = await OnlyRun();
        (run.State, run.DueAt, run.PausedAt).ShouldBe((RunState.Paused, Now.AddDays(2), Now));
    }

    [Fact]
    public async Task PauseTwice_CountsEachPauseOnce()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, afterHours = 240, onPause = "move_date" });
        Factory.Time.Advance(TimeSpan.FromDays(4));
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(20));
        await Resume(id);
        Factory.Time.Advance(TimeSpan.FromDays(3));
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(20));

        await Resume(id);

        var run = await OnlyRun();
        run.DueAt.ShouldBe(Now.AddDays(3));
        run.DueRule.ShouldBe("10 days after saving, not counting the time it was paused");
    }

    [Fact]
    public async Task Pause_DuringTheRun_HasOneOutcome()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        Factory.Time.Advance(TimeSpan.FromDays(1));
        _otherWriter.Run(() => ChangeDb(db =>
        {
            db.ScheduledRuns.Single().Pause(Now);
            db.SaveChanges();
        }));

        await RunScheduledAsync();

        _otherWriter.HasRun.ShouldBeTrue();
        (await OnlyRun()).State.ShouldBe(RunState.Paused);
        (await History("note.edited")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Retry_OnAPausedRecord_IsPaused()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, noteId = Guid.NewGuid() });
        Factory.Time.Advance(TimeSpan.FromDays(1));
        await RunScheduledAsync();
        await Pause(id);
        var run = await OnlyRun();
        run.State.ShouldBe(RunState.NeedsAttention);

        (await PreviewAndExecuteLater("retry_scheduled_run", new { runId = run.Id })).execute.ShouldSucceed();

        (await OnlyRun()).State.ShouldBe(RunState.Paused);
        (await RunScheduledAsync()).ShouldBe(0);
        await Resume(id);
        (await RunScheduledAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Move_WhilePaused_StaysPausedWithTheNewDate()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id, onPause = "move_date" });
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(3));
        var date = Now.AddDays(6);

        (await PreviewAndExecuteLater("move_scheduled_run", new { runId = (await OnlyRun()).Id, dueAt = date })).execute.ShouldSucceed();

        var run = await OnlyRun();
        (run.State, run.DueAt, run.PausedAt).ShouldBe((RunState.Paused, date, Now));
        Factory.Time.Advance(TimeSpan.FromDays(10));
        await Resume(id);
        (await OnlyRun()).DueAt.ShouldBe(Now + (date - run.PausedAt!.Value));
    }

    [Fact]
    public async Task Cancel_WhilePaused_Cancels()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });
        await Pause(id);

        (await PreviewAndExecuteLater("cancel_scheduled_run", new { runId = (await OnlyRun()).Id })).execute.ShouldSucceed();

        (await OnlyRun()).State.ShouldBe(RunState.Cancelled);
        await Resume(id);
        (await OnlyRun()).State.ShouldBe(RunState.Cancelled);
    }

    [Fact]
    public async Task Resume_AfterThePause_NewPlansRunAgain()
    {
        var id = await CreateNote();
        await Pause(id);
        await Resume(id);

        await Plan(new { subjectId = id });

        (await OnlyRun()).State.ShouldBe(RunState.Planned);
    }

    [Fact]
    public async Task Delete_PausedRecord_RemovesThePause()
    {
        var id = await CreateGroupedNote();
        await Plan(new { subjectId = id, subjectType = "GroupedNote", noteId = id });
        (await PreviewAndExecute("pause_schedule", new { subjectType = "GroupedNote", subjectId = id })).execute.ShouldSucceed();

        (await PreviewAndExecute("fixture_delete_grouped_note", new { noteId = id })).execute.ShouldSucceed();

        (await OnlyRun()).State.ShouldBe(RunState.Cancelled);
        (await WithDb(db => db.SchedulePauses.CountAsync(Ct))).ShouldBe(0);
    }

    [Fact]
    public async Task ExecuteLater_Pause_Succeeds()
    {
        var id = await CreateNote();
        await Plan(new { subjectId = id });

        var (p, e) = await PreviewAndExecuteLater("pause_schedule", new { subjectType = "Note", subjectId = id });

        e.ShouldSucceed();
        ChangeOf(p, "state").GetProperty("after").GetString().ShouldBe("Paused");
        (await OnlyRun()).PausedAt.ShouldBe(Now);
    }

    [Fact]
    public async Task ExecuteLater_Resume_Succeeds()
    {
        Factory.Time.SetUtcNow(new DateTimeOffset(2027, 6, 1, 12, 0, 0, TimeSpan.Zero));
        var id = await CreateNote();
        await Plan(new { subjectId = id, afterHours = 48, onPause = "move_date" });
        await Pause(id);
        Factory.Time.Advance(TimeSpan.FromDays(5));

        var (p, e) = await PreviewAndExecuteLater("resume_schedule", new { subjectType = "Note", subjectId = id });

        e.ShouldSucceed();
        p.Body.GetProperty("summary").GetString().ShouldNotBeNull().ShouldContain("2027-06-08 13:00");
        ChangeOf(p, "dueAt").GetProperty("after").GetString().ShouldBe("when saved");
        (await OnlyRun()).DueAt.ShouldBe(Now.AddDays(2));
    }

    private async Task Pause(string id) => (await PreviewAndExecute("pause_schedule", new { subjectType = "Note", subjectId = id })).execute.ShouldSucceed();

    private async Task Resume(string id) => (await PreviewAndExecute("resume_schedule", new { subjectType = "Note", subjectId = id })).execute.ShouldSucceed();
}
