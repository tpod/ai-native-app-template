using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Common.Settings;

/// <summary>One end of a setting's range: a value, and either the business rule that sets it or a short reason.</summary>
public sealed class SettingBound<T>
{
    internal SettingBound(T value, BusinessRule? setBy, string? reason)
    {
        Value = value;
        SetBy = setBy;
        Reason = reason;
    }

    public T Value { get; }

    /// <summary>The hard rule that makes this the furthest a value may go. A setting may be stricter, never looser.</summary>
    public BusinessRule? SetBy { get; }

    /// <summary>Why the end is here, when no rule sets it.</summary>
    public string? Reason { get; }
}
