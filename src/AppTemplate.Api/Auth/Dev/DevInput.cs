using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using OneOf;

namespace AppTemplate.Api.Auth.Dev;

/// <summary>Reads what a developer typed in the form or sent in a header. Parsing only.</summary>
internal static class DevInput
{
    /// <summary>The user that calls without a name run as. Reserved, because it must always stay an administrator.</summary>
    public const string AgentName = "dev-agent";

    /// <summary>Trimmed and lowercased, so <c>Alice</c> and <c>alice</c> are one user.</summary>
    public static OneOf<string, ValidationError> Username(string? raw)
    {
        if (UserName.Create(raw?.ToLowerInvariant()).TryPickT1(out var error, out var name))
        {
            return error;
        }

        return name.Value == AgentName
            ? new ValidationError("dev_user.reserved", $"The name {AgentName} is reserved for calls without a name.", "Choose another name.")
            : name.Value;
    }

    /// <summary>Any number of role names, also comma-separated, ignoring case. None means no roles.</summary>
    public static OneOf<HashSet<Role>, ValidationError> Roles(IEnumerable<string?> raw)
    {
        HashSet<Role> roles = [];
        foreach (var text in Split(raw, ','))
        {
            // By name: Enum.TryParse would also take a number.
            var match = Enum.GetValues<Role>().Where(r => string.Equals(r.ToString(), text, StringComparison.OrdinalIgnoreCase)).ToList();
            if (match.Count == 0)
            {
                return new ValidationError(
                    "dev_user.unknown_role", $"'{text}' is not a role.", $"Use {string.Join(", ", Enum.GetNames<Role>())}, separated by commas.");
            }

            roles.Add(match[0]);
        }

        return roles;
    }

    /// <summary>Any number of scopes, separated by spaces or commas. None means no scopes.</summary>
    public static OneOf<HashSet<string>, ValidationError> Scopes(IEnumerable<string?> raw)
    {
        HashSet<string> scopes = new(Split(raw, ' ', ','), StringComparer.Ordinal);
        return scopes.FirstOrDefault(s => !AppScopes.All.Contains(s)) is { } unknown
            ? new ValidationError("dev_user.unknown_scope", $"'{unknown}' is not a scope.", $"Use {string.Join(" or ", AppScopes.All)}.")
            : scopes;
    }

    private static IEnumerable<string> Split(IEnumerable<string?> raw, params char[] separators)
        => raw.SelectMany(v => (v ?? "").Split(separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
