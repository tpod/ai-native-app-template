namespace AppTemplate.Domain.Common.Rules;

/// <summary>One or more hard rules stop the operation. Every hard rule uses this error; the rule ids are in <c>details.rules</c>.</summary>
[Error("rule.blocked", ErrorKind.Conflict, "Blocked by a business rule")]
public sealed record RuleBlocked(IReadOnlyList<RuleFinding> Findings) : AppError
{
    public override string Message => string.Join(" ", Findings.Select(f => f.Message));

    public override string Suggestion => string.Join(" ", Findings.Select(f => f.Suggestion).Distinct(StringComparer.Ordinal));

    public override object? Details => new { rules = Findings.Select(BrokenRule.From).ToList(), retryAfter = RetryAfter };

    /// <summary>When no broken rule stops the operation any more, or null when that is not known.</summary>
    public DateTimeOffset? RetryAfter => BrokenRule.RetryAfterAll(Findings);
}
