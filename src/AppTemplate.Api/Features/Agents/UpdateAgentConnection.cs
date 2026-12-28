using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Common;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Agents;

/// <param name="Permissions">Everything the agent may do from now on; what is left out is taken away.</param>
public sealed record UpdateAgentConnectionInput(Guid ConnectionId, string Name, IReadOnlyList<string> Permissions);

[Action(
    "update_agent_connection",
    "Rename one of your agents and change what it may do, from its next call. Its token stays the same, and its last day too.",
    Permission = AgentTokenHandler.ConnectPermission,
    PeopleOnly = true)]
public sealed class UpdateAgentConnection(GrantablePermissions grantable, IOptions<SettingsOptions> settings)
    : IMutation<UpdateAgentConnectionInput, AgentConnection>
{
    public async Task<OneOf<AgentConnection, AgentConnectionNotFound>> Load(UpdateAgentConnectionInput input, ActionContext ctx)
        => await AgentConnectionLookup.FindOwn(input.ConnectionId, ctx) is { } connection
            ? connection
            : new AgentConnectionNotFound(AgentConnectionId.From(input.ConnectionId));

    public Task<OneOf<Success, AgentPermissionNotHeld, AgentConnectionEnded, ValidationFailed>> Apply(
        AgentConnection target, UpdateAgentConnectionInput input, ActionContext ctx)
        => Task.FromResult(Update(target, input, ctx));

    public string Summarize(AgentConnection target, UpdateAgentConnectionInput input) => $"Change agent '{target.Name.Value}'.";

    public object ToResult(AgentConnection target)
        => new UpdatedAgentConnectionDto(target.Id.Value, target.Name.Value, target.Permissions.Names, target.LastDay);

    private OneOf<Success, AgentPermissionNotHeld, AgentConnectionEnded, ValidationFailed> Update(
        AgentConnection target, UpdateAgentConnectionInput input, ActionContext ctx)
    {
        if (AgentName.Create(input.Name).TryPickT1(out var badName, out var name))
        {
            return ValidationFailed.For("name", badName);
        }

        if (AgentPermissions.Create(input.Permissions).TryPickT1(out var badPermissions, out var permissions))
        {
            return ValidationFailed.For("permissions", badPermissions);
        }

        return target.Update(
                name, permissions, AgentConnectionLookup.Today(ctx, settings.Value), grantable.NamesFor(AgentConnectionLookup.OwnerOf(ctx)))
            .Match<OneOf<Success, AgentPermissionNotHeld, AgentConnectionEnded, ValidationFailed>>(ok => ok, notHeld => notHeld, ended => ended);
    }
}
