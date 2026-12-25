namespace AppTemplate.Domain.Common.Rules;

/// <summary>A broken rule as callers see it, in an error's <c>details.rules</c>.</summary>
public sealed record BrokenRule(
    string Id,
    RuleStrength Strength,
    string Statement,
    string Owner,
    IReadOnlyList<RuleSource> Sources,
    string Message,
    string Suggestion,
    DateTimeOffset? RetryAfter)
{
    public static BrokenRule From(RuleFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        var rule = finding.Rule;
        return new(rule.Id, rule.Strength, finding.Statement, rule.Owner, rule.Sources, finding.Message, finding.Suggestion, finding.RetryAfter);
    }

    /// <summary>When every finding is gone: the latest of their times, or null when one of them has no known time.</summary>
    public static DateTimeOffset? RetryAfterAll(IReadOnlyList<RuleFinding> findings)
        => findings.Any(f => f.RetryAfter is null) ? null : findings.Max(f => f.RetryAfter);
}
