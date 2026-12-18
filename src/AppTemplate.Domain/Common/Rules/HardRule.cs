namespace AppTemplate.Domain.Common.Rules;

/// <summary>A rule that blocks. Nobody can override it.</summary>
public sealed class HardRule : BusinessRule
{
    public override RuleStrength Strength => RuleStrength.Hard;
}
