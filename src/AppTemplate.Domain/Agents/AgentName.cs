using AppTemplate.Domain.Common;
using OneOf;

namespace AppTemplate.Domain.Agents;

/// <summary>What a user calls their agent, such as "Claude Code on laptop". Not unique. History shows it to others.</summary>
public sealed record AgentName : IValueObject<AgentName, string>
{
    public const int MaxLength = 100;

    private AgentName(string value) => Value = value;

    public string Value { get; }

    public static OneOf<AgentName, ValidationError> Create(string? raw)
    {
        var trimmed = raw?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return new ValidationError("agent_name.empty", "Agent name is empty.", "Provide a non-blank name, such as the program and the computer it runs on.");
        }

        if (trimmed.Length > MaxLength)
        {
            return new ValidationError(
                "agent_name.too_long",
                $"Agent name is {trimmed.Length} characters; the maximum is {MaxLength}.",
                $"Shorten the name to at most {MaxLength} characters.");
        }

        // Postgres cannot store it.
        if (trimmed.Contains('\0'))
        {
            return new ValidationError("agent_name.invalid_character", "Agent name contains a NUL character.", "Remove the NUL character (U+0000).");
        }

        return new AgentName(trimmed);
    }

    public static AgentName FromTrusted(string value) => new(value);
}
