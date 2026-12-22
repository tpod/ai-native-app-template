using AppTemplate.Api.Auth;

namespace AppTemplate.Api.Actions;

/// <summary>Who makes a call: the channel, the MCP client name when known, and the user. Stored on each history row.</summary>
/// <param name="Channel"><c>http</c>, <c>mcp</c> or <c>in_process</c>.</param>
/// <param name="Client">The MCP client's name, or null when the channel has none or the client did not say.</param>
/// <param name="User">The signed-in user. Null is refused with <c>auth.required</c>, except for <see cref="InProcess"/>.</param>
public sealed record ActionCaller(string Channel, string? Client, CallerIdentity? User)
{
    public const string HttpChannel = "http";
    public const string McpChannel = "mcp";
    public const string InProcessChannel = "in_process";

    /// <summary>The system itself (imports, jobs, event handlers), through <see cref="ActionRunner"/>. It has no user and may do everything.</summary>
    public static ActionCaller InProcess { get; } = new(InProcessChannel, null, null);

    /// <summary>The only caller that skips the permission check. A missing user on any other channel never does.</summary>
    public bool IsSystem => Channel == InProcessChannel && User is null;

    public static ActionCaller Http(CallerIdentity? user) => new(HttpChannel, null, user);

    /// <summary>
    /// The client name is client-supplied, so it is trimmed and cut to <see cref="ClientMaxLength"/>: an over-long name
    /// must never fail the save (providers such as Postgres enforce the column length).
    /// </summary>
    public static ActionCaller Mcp(string? client, CallerIdentity? user)
    {
        var name = client?.Trim();
        return new(McpChannel, string.IsNullOrEmpty(name) ? null : name[..Math.Min(name.Length, ClientMaxLength)], user);
    }

    /// <summary>Matches the <c>History.Client</c> column length.</summary>
    public const int ClientMaxLength = 200;
}
