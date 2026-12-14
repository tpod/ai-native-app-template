namespace AppTemplate.Domain.Common.Rules;

public enum RuleStrength
{
    /// <summary>Blocks; nobody can override it.</summary>
    Hard,

    /// <summary>Warns; a caller can override it with a reason.</summary>
    Soft,
}
