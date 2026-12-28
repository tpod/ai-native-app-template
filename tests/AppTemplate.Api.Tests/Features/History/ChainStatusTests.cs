using AppTemplate.Api.Features.History;
using Shouldly;

namespace AppTemplate.Api.Tests.Features.History;

/// <summary>What the steps of a chain say about the chain as a whole.</summary>
public sealed class ChainStatusTests
{
    private static readonly DateTimeOffset Monday = new(2026, 1, 5, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(ChainState.Finished, 0)]
    [InlineData(ChainState.Waiting, 1, ChainStepState.Planned)]
    [InlineData(ChainState.Paused, 2, ChainStepState.Paused, ChainStepState.Paused)]
    [InlineData(ChainState.Waiting, 2, ChainStepState.Paused, ChainStepState.Planned)]
    [InlineData(ChainState.Working, 2, ChainStepState.Planned, ChainStepState.Retrying)]
    [InlineData(ChainState.Working, 1, ChainStepState.Working)]
    [InlineData(ChainState.NeedsAttention, 2, ChainStepState.Working, ChainStepState.NeedsAttention)]
    [InlineData(ChainState.NeedsAttention, 0, ChainStepState.GaveUp)]
    [InlineData(ChainState.NeedsAttention, 1, ChainStepState.GaveUp, ChainStepState.Planned)]
    [InlineData(ChainState.Finished, 0, ChainStepState.CalledOff)]
    [InlineData(ChainState.Finished, 0, ChainStepState.Moved)]
    [InlineData(ChainState.Finished, 0, ChainStepState.Done)]
    public void Of_Steps_FirstStateThatAppliesWins(ChainState state, int openSteps, params ChainStepState[] steps)
    {
        var status = ChainStatus.Of([.. steps.Select(s => Step(s))]);

        (status.State, status.OpenSteps).ShouldBe((state, openSteps));
    }

    [Fact]
    public void Of_SeveralPlannedRuns_NamesTheNearest()
    {
        var status = ChainStatus.Of(
        [
            Step(ChainStepState.Planned, "remind", Monday.AddDays(7)),
            Step(ChainStepState.Planned, "close", Monday),
            Step(ChainStepState.Paused, "expire", Monday.AddDays(-1)),
            Step(ChainStepState.CalledOff, "warn", Monday.AddDays(-2)),
        ]);

        (status.State, status.NextAction, status.NextAt).ShouldBe((ChainState.Waiting, "close", Monday));
    }

    [Fact]
    public void Of_RunThatIsTriedAgain_SaysWhen()
    {
        var status = ChainStatus.Of([Step(ChainStepState.Planned, "close", Monday, Monday.AddMinutes(5))]);

        (status.State, status.NextAt).ShouldBe((ChainState.Waiting, Monday.AddMinutes(5)));
    }

    [Fact]
    public void Of_Retrying_SaysWhenItIsTriedAgain()
    {
        var status = ChainStatus.Of(
        [
            Step(ChainStepState.Retrying, nextAttemptAt: Monday.AddMinutes(5)),
            Step(ChainStepState.Retrying, nextAttemptAt: Monday),
            Step(ChainStepState.Planned, "close", Monday.AddDays(-1)),
        ]);

        (status.State, status.NextAction, status.NextAt).ShouldBe((ChainState.Working, null, Monday));
    }

    [Fact]
    public void Of_HiddenPlannedRun_HasNoDate()
    {
        var status = ChainStatus.Of([Step(ChainStepState.Planned)]);

        (status.State, status.NextAction, status.NextAt).ShouldBe((ChainState.Waiting, null, null));
    }

    [Fact]
    public void Of_RunThatNeedsAttention_NamesItWithoutADate()
    {
        var status = ChainStatus.Of([Step(ChainStepState.NeedsAttention, "close", Monday)]);

        (status.State, status.NextAction, status.NextAt).ShouldBe((ChainState.NeedsAttention, "close", null));
    }

    private static ChainStepDto Step(ChainStepState state, string? action = null, DateTimeOffset? dueAt = null, DateTimeOffset? nextAttemptAt = null)
        => new(
            state is ChainStepState.Working or ChainStepState.Retrying or ChainStepState.GaveUp ? ChainStepKind.Handler : ChainStepKind.Run,
            state, false, null, action, null, dueAt, null, nextAttemptAt, null, null, null, null);
}
