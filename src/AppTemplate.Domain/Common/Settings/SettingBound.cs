using AppTemplate.Domain.Common.Rules;

namespace AppTemplate.Domain.Common.Settings;

/// <summary>Creates the ends of a setting's range.</summary>
public static class SettingBound
{
    /// <summary>An end set by a business rule, usually a hard rule that blocks beyond it.</summary>
    public static SettingBound<T> Of<T>(T value, BusinessRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new(value, rule, null);
    }

    /// <summary>An end with a reason, when no rule sets it.</summary>
    public static SettingBound<T> Of<T>(T value, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return new(value, null, reason);
    }
}
