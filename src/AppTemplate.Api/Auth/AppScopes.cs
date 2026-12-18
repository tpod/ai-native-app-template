namespace AppTemplate.Api.Auth;

/// <summary>What an agent may do on its user's behalf. A web session always has every scope.</summary>
public static class AppScopes
{
    /// <summary>Queries.</summary>
    public const string Read = "app.read";

    /// <summary>Previews and executes, and everything in <see cref="Read"/>.</summary>
    public const string Write = "app.write";

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal) { Read, Write };
}
