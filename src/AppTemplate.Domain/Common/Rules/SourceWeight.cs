namespace AppTemplate.Domain.Common.Rules;

/// <summary>How binding a source is for this rule. Always shown together with the source's type.</summary>
public enum SourceWeight
{
    /// <summary>The rule follows from this source.</summary>
    Binding,

    /// <summary>Recommends the rule without requiring it.</summary>
    Guiding,

    /// <summary>Explains why the rule exists.</summary>
    Background,
}
