using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.History;

/// <summary>Turns history rows into what the queries return, with the names of the users and the overridden rules.</summary>
internal static class HistoryEntryDtos
{
    /// <summary>One item for each row, in the same order.</summary>
    public static async Task<List<HistoryEntryDto>> From(IReadOnlyCollection<HistoryEntry> rows, ActionContext ctx)
    {
        List<Guid> executions = [.. rows.Select(h => h.ExecutionId).Distinct()];
        var overridden = (await ctx.Db.RuleOverrides.AsNoTracking()
                .Where(o => executions.Contains(o.ExecutionId)).OrderBy(o => o.Id).ToListAsync(ctx.CancellationToken))
            .ToLookup(o => o.ExecutionId, o => new OverriddenRuleDto(o.RuleId, o.Statement, o.Message));

        List<UserId> users = [.. rows.Select(h => h.UserId).OfType<Guid>().Distinct().Select(UserId.From)];
        var names = await ctx.Db.Users.AsNoTracking()
            .Where(u => users.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id.Value, u => u.Name.Value, ctx.CancellationToken);

        return [.. rows.Select(h => new HistoryEntryDto(
            h.Id, h.EventType, h.EventVersion, h.OccurredAt, h.AggregateVersion, h.Action, h.Channel, h.Client,
            h.UserId, h.UserId is { } userId ? names.GetValueOrDefault(userId) : null, h.Reason, h.TraceId, h.ExecutionId, [.. overridden[h.ExecutionId]], JsonDocument.Parse(h.Payload).RootElement.Clone()))];
    }
}
