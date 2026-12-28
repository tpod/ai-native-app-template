using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Domain.Agents;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Agents;

/// <summary>Also names disconnected agents: history outlives them.</summary>
public sealed class AgentRecordNames : IRecordNames
{
    public string AggregateType => nameof(AgentConnection);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<AgentConnectionId> wanted = [.. ids.Select(AgentConnectionId.From)];
        return await db.AgentConnections.AsNoTracking()
            .Where(c => wanted.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id.Value, c => c.Name.Value, ct);
    }
}
