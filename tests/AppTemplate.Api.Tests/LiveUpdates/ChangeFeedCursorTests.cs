using AppTemplate.Api.Actions.LiveUpdates;
using AppTemplate.Api.Data;
using Shouldly;

namespace AppTemplate.Api.Tests.LiveUpdates;

/// <summary>Ids are handed out before commit, so a lower id can appear after a higher one.</summary>
public sealed class ChangeFeedCursorTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly ChangeFeedCursor _cursor = new(TimeSpan.FromSeconds(5));

    [Fact]
    public void Accept_SameRowsTwice_ReturnsThemOnce()
    {
        Accept(0, 11).ShouldBe([11]);

        Accept(1, 11).ShouldBeEmpty();
    }

    [Fact]
    public void Accept_LowerIdAppearsLater_ReturnsIt()
    {
        Accept(0, 11);

        Accept(1, 10, 11).ShouldBe([10]);
    }

    [Fact]
    public void SafeId_WithinWindow_DoesNotAdvance()
    {
        Accept(0, 11);
        Accept(4.9, 11);

        _cursor.SafeId.ShouldBeLessThan(11);
    }

    [Fact]
    public void SafeId_AfterWindow_Advances()
    {
        Accept(0, 11);
        Accept(5, 11);

        _cursor.SafeId.ShouldBe(11);
    }

    [Fact]
    public void SafeId_LateLowerId_HoldsBackHigherOnes()
    {
        Accept(0, 11);
        Accept(4, 10, 11);

        Accept(5, 10, 11);
        _cursor.SafeId.ShouldBeLessThan(10);

        Accept(9, 10, 11);
        _cursor.SafeId.ShouldBe(11);
    }

    [Fact]
    public void Start_ExistingIds_ReturnsOnlyNewAndLateRows()
    {
        _cursor.Start([5, 7, 8], Start);

        _cursor.SafeId.ShouldBe(4);
        Accept(1, 5, 6, 7, 8, 9).ShouldBe([6, 9]);
    }

    [Fact]
    public void Start_EmptyHistory_StartsAtZero()
    {
        _cursor.Start([], Start);

        _cursor.SafeId.ShouldBe(0);
    }

    private IEnumerable<long> Accept(double seconds, params long[] ids)
        => [.. _cursor.Accept([.. ids.Select(id => new ChangeRow(id, "Note", "n", 1, null, null, Start))], Start.AddSeconds(seconds)).Select(r => r.Id)];
}
