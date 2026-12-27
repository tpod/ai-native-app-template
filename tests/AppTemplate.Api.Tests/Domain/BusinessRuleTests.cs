using AppTemplate.Api.Tests.Fixtures.Notes;
using AppTemplate.Domain.Common.Rules;
using Shouldly;

namespace AppTemplate.Api.Tests.Domain;

public sealed class BusinessRuleTests
{
    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);

    private static HardRule Rule(string id, DateTimeOffset? validTo = null) => new()
    {
        Id = id,
        Statement = "Statement.",
        Owner = "Owner",
        Topic = NoteRules.Topic,
        ValidFrom = From,
        ValidTo = validTo,
        Sources = [new(SourceType.InternalDecision, "Decision 1", null, SourceWeight.Binding, "The whole rule")],
    };

    [Theory]
    [InlineData(-1, RuleOutcome.NotInForce)]
    [InlineData(0, RuleOutcome.Broken)]
    [InlineData(30, RuleOutcome.Broken)]
    [InlineData(31, RuleOutcome.NotInForce)]
    public void When_BrokenRuleAroundItsValidity_IsBrokenOnlyInForce(int days, RuleOutcome expected)
        => Rule("a.b", To).When(From.AddDays(days), broken: true, "m", "s").Outcome.ShouldBe(expected);

    [Fact]
    public void When_NoEndAndNotBroken_IsOk()
        => Rule("a.b").When(From.AddYears(50), broken: false, "m", "s").Outcome.ShouldBe(RuleOutcome.Ok);

    [Fact]
    public void Blocked_NoBrokenRule_IsNull()
        => RuleCheck.Of(Rule("a.b").When(From, false, "m", "s")).Blocked.ShouldBeNull();

    [Fact]
    public void Blocked_SomeBroken_HoldsOnlyTheBroken()
    {
        var check = RuleCheck.Of(Rule("a.one").When(From, true, "One.", "Do this."), Rule("a.two").When(From, false, "Two.", "Do that."));

        var blocked = check.Blocked.ShouldNotBeNull();

        blocked.Findings.ShouldHaveSingleItem().Rule.Id.ShouldBe("a.one");
        blocked.Message.ShouldBe("One.");
        blocked.Suggestion.ShouldBe("Do this.");
    }

    [Fact]
    public void RetryAfter_AllKnown_IsTheLatest()
        => RuleCheck.Of(Rule("a.one").When(From, true, "m", "s", From.AddHours(1)), Rule("a.two").When(From, true, "m", "s", From.AddHours(2)))
            .Blocked!.RetryAfter.ShouldBe(From.AddHours(2));

    [Fact]
    public void RetryAfter_OneUnknown_IsNull()
        => RuleCheck.Of(Rule("a.one").When(From, true, "m", "s", From.AddHours(1)), Rule("a.two").When(From, true, "m", "s"))
            .Blocked!.RetryAfter.ShouldBeNull();
}
