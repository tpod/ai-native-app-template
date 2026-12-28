using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Lists;
using AppTemplate.Api.Auth.Agents;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OneOf;

namespace AppTemplate.Api.Features.Agents;

public enum AgentConnectionSort
{
    Name,
    LastDay,
}

public sealed record ListAgentConnectionsInput(
    int? Page = null,
    int? PageSize = null,
    string? Search = null,
    AgentConnectionSort? Sort = null,
    bool? Descending = null,
    bool? IncludeCounts = null) : IListInput<AgentConnectionSort>;

[Query(
    "list_agent_connections",
    "List the AI agents that work for you, ordered by name, with what each may do and when it last called. Search matches part of the name. Disconnected agents are left out.",
    Permission = AgentTokenHandler.ConnectPermission,
    PeopleOnly = true)]
public sealed class ListAgentConnections(IOptions<SettingsOptions> settings) : IQuery<ListAgentConnectionsInput, Page<AgentConnectionDto>>
{
    private static readonly ListDefinition<AgentConnection, ListAgentConnectionsInput, AgentConnectionSort> List =
        ListDefinition.For<AgentConnection, ListAgentConnectionsInput, AgentConnectionSort>(c => c.Id)
            .Search(c => c.Name)
            .Sort(AgentConnectionSort.Name, c => c.Name)
            .Sort(AgentConnectionSort.LastDay, c => c.LastDay)
            .Build();

    public async Task<OneOf<Page<AgentConnectionDto>>> Run(ListAgentConnectionsInput input, ActionContext ctx)
    {
        var owner = AgentConnectionLookup.OwnerOf(ctx).Id;
        var today = AgentConnectionLookup.Today(ctx, settings.Value);
        return await List.ToPage(
            ctx.Db.AgentConnections.AsNoTracking().Where(c => c.UserId == owner && !c.IsDisconnected),
            input,
            c => new AgentConnectionDto(
                c.Id.Value, c.Name.Value, c.Permissions.Names, c.LastDay, c.LastDay < today ? AgentStatus.Ended : AgentStatus.Active,
                EF.Property<DateTimeOffset?>(c, AgentConnectionConfiguration.LastUsedAt)),
            ctx.CancellationToken);
    }
}
