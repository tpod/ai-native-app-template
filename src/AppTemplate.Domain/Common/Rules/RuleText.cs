using System.Text.RegularExpressions;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Common.Rules;

/// <summary>Writes a rule's statement with the values of the settings it names.</summary>
public static partial class RuleText
{
    /// <summary>
    /// Replaces each <c>{setting.name}</c> of one of <see cref="BusinessRule.Settings"/> with the value's text, and
    /// <c>{setting.name:unit}</c> with the text and the unit. Other braces stay as they are.
    /// </summary>
    /// <exception cref="InvalidOperationException">A setting of the rule has no value in <paramref name="values"/>: a programming error.</exception>
    public static string Render(BusinessRule rule, IReadOnlyList<ISettingValue> values)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(values);
        if (rule.Settings.Count == 0)
        {
            return rule.Statement;
        }

        foreach (var setting in rule.Settings.Where(s => !values.Any(v => v.Name == s.Name)))
        {
            throw new InvalidOperationException(
                $"Business rule '{rule.Id}' reads the setting '{setting.Name}', but its finding has no value for it. "
                + "Pass the value the check used to When(..., settings: [...]).");
        }

        return Placeholder().Replace(rule.Statement, match =>
        {
            if (rule.Settings.All(s => s.Name != match.Groups["name"].Value))
            {
                return match.Value;
            }

            var value = values.First(v => v.Name == match.Groups["name"].Value);
            return match.Groups["unit"].Success && value.Unit.Length > 0 ? $"{value.Text} {value.Unit}" : value.Text;
        });
    }

    /// <summary>The setting names in a statement's braces, in order, each once.</summary>
    public static IReadOnlyList<string> PlaceholdersOf(string statement)
        => [.. Placeholder().Matches(statement).Select(m => m.Groups["name"].Value).Distinct(StringComparer.Ordinal)];

    [GeneratedRegex(@"\{(?<name>[a-z_]+\.[a-z_]+)(?<unit>:unit)?\}")]
    private static partial Regex Placeholder();
}
