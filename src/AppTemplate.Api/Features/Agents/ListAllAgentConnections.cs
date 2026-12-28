using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OneOf;

namespace AppTemplate.Api.Features.Agents;

public sealed record ListAllAgentConnectionsInput(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    AgentConnectionSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<AgentConnectionSort>;

[Query(
    "list_all_agent_connections",
    "List everyone's AI agents, ordered by name, with the user each works for. Search matches part of the agent's name. Disconnected agents are left out.",
    Permission = "users.read",
    PeopleOnly = true)]
public sealed class ListAllAgentConnections(IOptions<SettingsOptions> settings) : IQuery<ListAllAgentConnectionsInput, Page<OwnedAgentConnectionDto>>
{
    private static readonly ListDefinition<AgentConnection, ListAllAgentConnectionsInput, AgentConnectionSort> List =
        ListDefinition.For<AgentConnection, ListAllAgentConnectionsInput, AgentConnectionSort>(c => c.Id)
            .Search(c => c.Name)
            .Sort(AgentConnectionSort.Name, c => c.Name)
            .Sort(AgentConnectionSort.LastDay, c => c.LastDay)
            .Build();

    public async Task<OneOf<Page<OwnedAgentConnectionDto>>> Run(ListAllAgentConnectionsInput input, ActionContext ctx)
    {
        var today = AgentConnectionLookup.Today(ctx, settings.Value);
        var users = ctx.Db.Users;
        return await List.ToPage(
            ctx.Db.AgentConnections.AsNoTracking().Where(c => !c.IsDisconnected),
            input,
            c => new OwnedAgentConnectionDto(
                c.Id.Value, c.Name.Value, c.Permissions.Names, c.LastDay, c.LastDay < today ? AgentStatus.Ended : AgentStatus.Active,
                EF.Property<DateTimeOffset?>(c, AgentConnectionConfiguration.LastUsedAt),
                c.UserId.Value, users.Where(u => u.Id == c.UserId).Select(u => u.Name).First().Value),
            ctx.CancellationToken);
    }
}
