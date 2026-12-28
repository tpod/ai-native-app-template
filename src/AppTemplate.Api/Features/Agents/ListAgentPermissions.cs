using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth.Agents;
using OneOf;

namespace AppTemplate.Api.Features.Agents;

public sealed record ListAgentPermissionsInput;

[Query(
    "list_agent_permissions",
    "List what you can allow an agent: each permission you have, whether it reads or changes data, and the actions that need it.",
    Permission = AgentTokenHandler.ConnectPermission,
    PeopleOnly = true)]
public sealed class ListAgentPermissions(GrantablePermissions grantable) : IQuery<ListAgentPermissionsInput, IReadOnlyList<GrantablePermission>>
{
    public Task<OneOf<IReadOnlyList<GrantablePermission>>> Run(ListAgentPermissionsInput input, ActionContext ctx)
        => Task.FromResult(OneOf<IReadOnlyList<GrantablePermission>>.FromT0(grantable.For(AgentConnectionLookup.OwnerOf(ctx))));
}
