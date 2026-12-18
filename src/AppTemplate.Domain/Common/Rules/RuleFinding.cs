namespace AppTemplate.Domain.Common.Rules;

/// <summary>The result of evaluating one rule. <see cref="Message"/> and <see cref="Suggestion"/> matter only when it is broken.</summary>
public sealed record RuleFinding(BusinessRule Rule, RuleOutcome Outcome, string Message, string Suggestion, DateTimeOffset? RetryAfter)
{
    public bool IsBroken => Outcome == RuleOutcome.Broken;
}
