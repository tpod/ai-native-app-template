using System.Text.RegularExpressions;
using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Agents;

/// <summary>What an agent may do at most: at least one permission name, such as <c>users.read</c>.</summary>
public sealed partial record AgentPermissions : IValueObject<AgentPermissions, string>
{
    private AgentPermissions(string value) => Value = value;

    /// <summary>The distinct names in ordinal order, joined with commas.</summary>
    public string Value { get; }

    public IReadOnlyList<string> Names => Value.Split(',');

    public static OneOf<AgentPermissions, ValidationError> Create(IReadOnlyList<string>? names)
    {
        const string suggestion = "Use names returned by list_agent_permissions.";
        if (names is null || names.Count == 0)
        {
            return new ValidationError("agent_permissions.empty", "The agent has no permissions.", $"Allow at least one permission. {suggestion}");
        }

        // JSON arrays may hold null elements, which nullable annotations do not stop.
        var malformed = names.FirstOrDefault(n => n is null || !NamePattern().IsMatch(n));
        if (malformed is not null || names.Contains(null!))
        {
            return new ValidationError("agent_permissions.malformed", $"'{malformed}' is not the name of a permission.", suggestion);
        }

        return new AgentPermissions(string.Join(',', names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)));
    }

    public static AgentPermissions FromTrusted(string value) => new(value);

    [GeneratedRegex(@"^[a-z_]+\.[a-z_]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}
