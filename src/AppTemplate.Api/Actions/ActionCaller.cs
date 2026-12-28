using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Auth;

namespace AppTemplate.Api.Actions;

/// <summary>Who makes a call: the channel, the MCP client name when known, and the user. Stored on each history row.</summary>
/// <param name="Channel"><c>http</c>, <c>mcp</c> or <c>in_process</c>.</param>
/// <param name="Client">The MCP client's name, or null when the channel has none or the client did not say.</param>
/// <param name="User">The signed-in user. Null is refused with <c>auth.required</c>, except for <see cref="InProcess"/> callers.</param>
public sealed record ActionCaller(string Channel, string? Client, CallerIdentity? User)
{
    public const string HttpChannel = "http";
    public const string McpChannel = "mcp";
    public const string InProcessChannel = "in_process";

    /// <summary>What set the call off. HTTP and MCP calls are requests; in-process calls carry their own.</summary>
    public Cause Cause { get; init; } = Cause.Request;

    /// <summary>The process step the call belongs to, when in-process code says so.</summary>
    public ProcessStep? Step { get; init; }

    /// <summary>The event delivery an in-process call started in, so the save can refuse it once the delivery ended.</summary>
    internal CauseScope.Delivery? Delivery { get; init; }

    /// <summary>The planned run this call executes, which its save marks as done. Null for every other call.</summary>
    internal ScheduledAttempt? ScheduledRun { get; init; }

    /// <summary>
    /// The system itself (imports, jobs, event handlers), through <see cref="ActionRunner"/>. It has no user and may do
    /// everything; the cause and step only say why, and never change that.
    /// </summary>
    public static ActionCaller InProcess(Cause cause, ProcessStep? step = null)
        => new(InProcessChannel, null, null) { Cause = cause, Step = step };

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
