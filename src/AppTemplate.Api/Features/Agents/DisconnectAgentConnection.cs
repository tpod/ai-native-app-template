using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Domain.Agents;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Agents;

public sealed record DisconnectAgentConnectionInput(Guid ConnectionId);

[Action(
    "disconnect_agent_connection",
    "Stop an agent for good: its token is refused from its next call. Your own agents, or anyone's when you manage users.",
    Destructive = true,
    Permission = AgentTokenHandler.ConnectPermission,
    PeopleOnly = true)]
public sealed class DisconnectAgentConnection : IMutation<DisconnectAgentConnectionInput, AgentConnection>
{
    public async Task<OneOf<AgentConnection, AgentConnectionNotFound>> Load(DisconnectAgentConnectionInput input, ActionContext ctx)
        => await AgentConnectionLookup.FindToDisconnect(input.ConnectionId, ctx) is { } connection
            ? connection
            : new AgentConnectionNotFound(AgentConnectionId.From(input.ConnectionId));

    public Task<OneOf<Success>> Apply(AgentConnection target, DisconnectAgentConnectionInput input, ActionContext ctx)
        => Task.FromResult(target.Disconnect());

    public string Summarize(AgentConnection target, DisconnectAgentConnectionInput input)
        => $"Disconnect agent '{target.Name.Value}'. Its token stops working at once.";

    public object ToResult(AgentConnection target) => new DisconnectedAgentDto(target.Id.Value);
}
