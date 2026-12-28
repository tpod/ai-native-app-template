using AppTemplate.Domain.Agents;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Data;

/// <summary>
/// Keeps when each agent last called. Bookkeeping, not business state: it raises no event, writes no history and leaves
/// <c>Version</c> alone, so an open preview of the connection stays valid.
/// </summary>
public sealed partial class AgentUsageStore(AppDbContext db, ILogger<AgentUsageStore> logger)
{
    /// <summary>A time younger than this is not written again.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>A failure is only logged: the agent's call must not fail over this.</summary>
    public async Task TouchAsync(AgentConnectionId id, DateTimeOffset now, CancellationToken ct)
    {
        try
        {
            await db.AgentConnections.Where(c => c.Id == id).ExecuteUpdateAsync(
                set => set.SetProperty(c => EF.Property<DateTimeOffset?>(c, AgentConnectionConfiguration.LastUsedAt), now), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            LogFailed(e, id.Value);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The last use of agent connection {ConnectionId} could not be stored.")]
    private partial void LogFailed(Exception exception, Guid connectionId);
}
