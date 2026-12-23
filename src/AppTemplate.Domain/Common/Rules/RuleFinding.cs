using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Common.Rules;

/// <summary>The result of evaluating one rule. <see cref="Message"/> and <see cref="Suggestion"/> matter only when it is broken.</summary>
/// <param name="Settings">The values of the rule's <see cref="BusinessRule.Settings"/> that the evaluation used.</param>
public sealed record RuleFinding(
    BusinessRule Rule, RuleOutcome Outcome, string Message, string Suggestion, DateTimeOffset? RetryAfter, IReadOnlyList<ISettingValue> Settings)
{
    /// <summary>The rule's statement with the values this evaluation used.</summary>
    public string Statement => RuleText.Render(Rule, Settings);

    public bool IsBroken => Outcome == RuleOutcome.Broken;
}
