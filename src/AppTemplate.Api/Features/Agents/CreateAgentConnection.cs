using System.Globalization;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Common;
using Microsoft.Extensions.Options;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Agents;

/// <param name="Name">What the user calls the agent. Others see it in history.</param>
/// <param name="Permissions">What it may do at most, from <c>list_agent_permissions</c>.</param>
/// <param name="LastDay">The last day it works, at most a year ahead. It cannot be moved later.</param>
public sealed record CreateAgentConnectionInput(string Name, IReadOnlyList<string> Permissions, DateOnly LastDay);

[Action(
    "create_agent_connection",
    "Connect an AI agent that works for you, limited to the given permissions. The execute result holds its token, shown only once: "
    + "disconnect the agent and connect it again to get a new one.",
    Permission = AgentTokenHandler.ConnectPermission,
    PeopleOnly = true)]
public sealed class CreateAgentConnection(AgentTokens tokens, GrantablePermissions grantable, IOptions<SettingsOptions> settings)
    : IMutation<CreateAgentConnectionInput, AgentConnection>
{
    public Task<OneOf<AgentConnection, AgentConnectionsDisabled, AgentPermissionNotHeld, AgentEndOutOfRange, ValidationFailed>> Load(
        CreateAgentConnectionInput input, ActionContext ctx)
        => Task.FromResult(Create(input, ctx));

    public Task<OneOf<Success>> Apply(AgentConnection target, CreateAgentConnectionInput input, ActionContext ctx)
        => Task.FromResult<OneOf<Success>>(new Success());

    public string Summarize(AgentConnection target, CreateAgentConnectionInput input)
        => $"Connect agent '{target.Name.Value}' until {target.LastDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} "
            + $"with {string.Join(", ", target.Permissions.Names)}.";

    public object ToResult(AgentConnection target)
        => new CreatedAgentConnectionDto(target.Id.Value, target.Name.Value, target.Permissions.Names, target.LastDay, tokens.TokenFor(target.Id));

    private OneOf<AgentConnection, AgentConnectionsDisabled, AgentPermissionNotHeld, AgentEndOutOfRange, ValidationFailed> Create(
        CreateAgentConnectionInput input, ActionContext ctx)
    {
        if (!tokens.IsEnabled)
        {
            return new AgentConnectionsDisabled();
        }

        if (AgentName.Create(input.Name).TryPickT1(out var badName, out var name))
        {
            return ValidationFailed.For("name", badName);
        }

        if (AgentPermissions.Create(input.Permissions).TryPickT1(out var badPermissions, out var permissions))
        {
            return ValidationFailed.For("permissions", badPermissions);
        }

        var owner = AgentConnectionLookup.OwnerOf(ctx);
        return AgentConnection.Create(
                AgentConnectionId.From(ctx.NewId()), owner.Id, name, permissions, input.LastDay,
                AgentConnectionLookup.Today(ctx, settings.Value), grantable.NamesFor(owner))
            .Match<OneOf<AgentConnection, AgentConnectionsDisabled, AgentPermissionNotHeld, AgentEndOutOfRange, ValidationFailed>>(
                connection =>
                {
                    ctx.Db.AgentConnections.Add(connection);
                    return connection;
                },
                notHeld => notHeld,
                outOfRange => outOfRange);
    }
}
