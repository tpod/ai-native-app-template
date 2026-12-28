using AppTemplate.Api.Data;
using AppTemplate.Domain.Common.Scheduling;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

public sealed class ScheduledRunTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly ScheduledCall Call = new(
        "do_it", 1, "{}", "group", "why", Now.AddDays(3), "in 3 days", null, null, OnPause.MoveDate);

    private static ScheduledRun Planned() => ScheduledRun.Plan(Guid.NewGuid(), "Note", "n1", "purpose", Call);

    [Fact]
    public void Plan_New_IsOpenAndReadyWhenDue()
    {
        var run = Planned();

        run.State.ShouldBe(RunState.Planned);
        run.OpenKey.ShouldBe("Note|n1|purpose");
        run.ReadyAt.ShouldBe(run.DueAt);
        run.Attempts.ShouldBe(0);
    }

    [Fact]
    public void Replan_SameValues_ChangesNothing()
    {
        var run = Planned();

        run.Replan(Call with { }).ShouldBeFalse();

        run.Attempts.ShouldBe(0);
    }

    [Fact]
    public void Replan_AfterAttention_StartsOver()
    {
        var run = Planned();
        run.Flag("note.locked", "no");

        run.Replan(Call).ShouldBeTrue();

        run.State.ShouldBe(RunState.Planned);
        run.LastError.ShouldBeNull();
        run.Failures.ShouldBe(0);
    }

    [Fact]
    public void Move_Planned_BumpsAttemptsAndSetsAnExactDate()
    {
        var run = ScheduledRun.Plan(Guid.NewGuid(), "Note", "n1", "purpose", Call with { LocalTime = new(9, 0), TimeZone = "Europe/London" });

        run.Move(Now.AddDays(1), "Moved by hand");

        run.Attempts.ShouldBe(1);
        run.LeaseUntil.ShouldBeNull();
        run.DueAt.ShouldBe(Now.AddDays(1));
        run.ReadyAt.ShouldBe(run.DueAt);
        run.LocalTime.ShouldBeNull();
        run.TimeZone.ShouldBeNull();
    }

    [Fact]
    public void Retry_NeedsAttention_IsReadyNowAndKeepsTheDate()
    {
        var run = Planned();
        run.Flag("note.locked", "no");

        run.Retry(Now);

        run.State.ShouldBe(RunState.Planned);
        run.ReadyAt.ShouldBe(Now);
        run.DueAt.ShouldBe(Call.DueAt);
    }

    [Fact]
    public void Cancel_Planned_FreesTheKey()
    {
        var run = Planned();

        run.Cancel(Now);

        run.State.ShouldBe(RunState.Cancelled);
        run.OpenKey.ShouldBeNull();
        run.CompletedAt.ShouldBe(Now);
        Should.Throw<InvalidOperationException>(() => run.Move(Now, "x"));
    }

    [Fact]
    public void Flag_LongError_IsCut()
    {
        var run = Planned();

        run.Flag("note.locked", new string('x', 5000));

        run.LastError.ShouldNotBeNull().Length.ShouldBe(ScheduledRun.LastErrorMaxLength);
        run.LastErrorCode.ShouldBe("note.locked");
        run.OpenKey.ShouldNotBeNull();
    }
}
