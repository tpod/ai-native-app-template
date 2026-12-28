using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Agents;

// None is an IWebhookEvent: who lets which agent do what is no receiver's business.
[Event("agent_connection.created", 1)]
public sealed record AgentConnectionCreated(
    Guid ConnectionId, Guid UserId, string Name, IReadOnlyList<string> Permissions, DateOnly LastDay) : IDomainEvent;

[Event("agent_connection.updated", 1)]
public sealed record AgentConnectionUpdated(Guid ConnectionId, string Name, IReadOnlyList<string> Permissions) : IDomainEvent;

[Event("agent_connection.disconnected", 1)]
public sealed record AgentConnectionDisconnected(Guid ConnectionId) : IDomainEvent;
