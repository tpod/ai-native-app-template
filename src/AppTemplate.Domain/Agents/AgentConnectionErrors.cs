using System.Globalization;
using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Agents;

/// <summary>Also the answer for another user's connection, so an id reveals nothing.</summary>
[Error("agent_connection.not_found", ErrorKind.NotFound, "Agent connection not found")]
public sealed record AgentConnectionNotFound(AgentConnectionId ConnectionId) : AppError
{
    public override string Message => $"You have no agent connection {ConnectionId.Value}.";
    public override string Suggestion => "Check the id; list_agent_connections returns your connections.";
    public override object? Details => new { connectionId = ConnectionId.Value };
}

/// <param name="Permissions">Only the ones that cannot be given.</param>
[Error("agent_connection.permission_not_held", ErrorKind.Conflict, "Permission not yours to give")]
public sealed record AgentPermissionNotHeld(IReadOnlyList<string> Permissions) : AppError
{
    public override string Message => $"You cannot allow an agent: {string.Join(", ", Permissions)}.";
    public override string Suggestion => "Leave them out; list_agent_permissions returns what you can allow.";
    public override object? Details => new { permissions = Permissions };
}

[Error("agent_connection.end_out_of_range", ErrorKind.Conflict, "Last day out of range")]
public sealed record AgentEndOutOfRange(DateOnly Earliest, DateOnly Latest) : AppError
{
    public override string Message => $"The last day must be from {Day(Earliest)} to {Day(Latest)}.";
    public override string Suggestion => "Choose a day in that range; connect the agent again when it ends.";
    public override object? Details => new { earliest = Earliest, latest = Latest };

    private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

[Error("agent_connection.ended", ErrorKind.Conflict, "Agent connection has ended")]
public sealed record AgentConnectionEnded(DateOnly LastDay) : AppError
{
    public override string Message => $"The connection ended after {LastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.";
    public override string Suggestion => "Disconnect it and connect the agent again.";
    public override object? Details => new { lastDay = LastDay };
}

[Error("agent_connection.disabled", ErrorKind.Precondition, "Agent connections are disabled")]
public sealed record AgentConnectionsDisabled : AppError
{
    public override string Message => "Agents cannot be connected: the app has no key to sign their tokens with.";
    public override string Suggestion => "Ask the operator to set Agents:SigningKey.";
}
