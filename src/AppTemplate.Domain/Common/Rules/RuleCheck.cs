namespace AppTemplate.Domain.Common.Rules;

/// <summary>
/// Every rule an aggregate evaluated for one operation, broken or not. The aggregate's check method is the only place
/// the rules are decided; the operation enforces it with <c>Enforce</c>.
/// </summary>
public sealed record RuleCheck(IReadOnlyList<RuleFinding> Findings)
{
    public static RuleCheck Of(params IReadOnlyList<RuleFinding> findings) => new(findings);

    /// <summary>The broken hard rules as one error, or null when none is broken.</summary>
    public RuleBlocked? Blocked
        => Findings.Where(f => f.IsBroken && f.Rule is HardRule).ToList() is { Count: > 0 } broken ? new RuleBlocked(broken) : null;
}
