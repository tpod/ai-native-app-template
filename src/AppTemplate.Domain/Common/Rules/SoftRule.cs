namespace AppTemplate.Domain.Common.Rules;

/// <summary>A rule that warns. A caller can override it by acknowledging it with a reason; in-process code cannot.</summary>
public sealed class SoftRule : BusinessRule
{
    public override RuleStrength Strength => RuleStrength.Soft;
}
