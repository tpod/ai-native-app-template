namespace AppTemplate.Api.Features.Agents;

public enum AgentStatus
{
    Active,

    /// <summary>Past its last day. Its token is refused; it stays in the list until its user disconnects it.</summary>
    Ended,
}

/// <param name="Permissions">What the agent may do at most. It never does more than its user may.</param>
/// <param name="LastDay">The last day it works, in the app's time zone.</param>
/// <param name="LastUsedAt">Exact to five minutes. Null when it has never called.</param>
public sealed record AgentConnectionDto(
    Guid Id, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay, AgentStatus Status, DateTimeOffset? LastUsedAt);

/// <param name="UserId">The user the agent works for.</param>
public sealed record OwnedAgentConnectionDto(
    Guid Id, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay, AgentStatus Status, DateTimeOffset? LastUsedAt,
    Guid UserId, string UserName);

/// <param name="Token">What the agent signs in with, returned only here.</param>
public sealed record CreatedAgentConnectionDto(Guid Id, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay, string Token);

public sealed record UpdatedAgentConnectionDto(Guid Id, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay);

public sealed record DisconnectedAgentDto(Guid Id);
