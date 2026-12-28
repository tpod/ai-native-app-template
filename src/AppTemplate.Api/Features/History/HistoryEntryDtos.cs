using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Agents;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.History;

/// <summary>
/// Turns history rows into what the queries return: the names of the users, the overridden rules, the cause, the
/// change that caused each one, whose change started its chain, how many changes that chain holds and the setting
/// values it read. Everything is loaded
/// for the whole page at once, and nothing of a record the caller may not see is shown.
/// </summary>
internal static class HistoryEntryDtos
{
    private const string SettingsRead = "settings.read";

    private static readonly JsonSerializerOptions StepJson = new(JsonSerializerDefaults.Web);

    /// <summary>One item for each row, in the same order.</summary>
    public static async Task<List<HistoryEntryDto>> From(IReadOnlyCollection<HistoryEntry> rows, ActionContext ctx, IEnumerable<IRecordNames> recordNames)
    {
        var ct = ctx.CancellationToken;
        List<Guid> executions = [.. rows.Select(h => h.ExecutionId).Distinct()];
        var overridden = (await ctx.Db.RuleOverrides.AsNoTracking()
                .Where(o => executions.Contains(o.ExecutionId)).OrderBy(o => o.Id).ToListAsync(ct))
            .ToLookup(o => o.ExecutionId, o => new OverriddenRuleDto(o.RuleId, o.Statement, o.Message));

        var causedBy = await CausedByAsync(rows, ctx, recordNames);
        var starters = await StartersAsync(rows, ctx);
        var settings = await SettingsUsedAsync(executions, ctx);
        List<Guid> chains = [.. rows.Select(h => h.CorrelationId).OfType<Guid>().Distinct()];
        var chainSizes = await ChainSizesAsync(chains, ctx);
        var unfinished = await ChainUnfinishedAsync(chains, ctx);

        List<UserId> users = [.. rows.Select(h => h.UserId).Concat(starters.Values.Select(s => (Guid?)s.UserId)).OfType<Guid>().Distinct().Select(UserId.From)];
        var names = await ctx.Db.Users.AsNoTracking()
            .Where(u => users.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id.Value, u => u.Name.Value, ct);
        var agents = await AgentNamesAsync(rows.Select(h => h.AgentConnectionId).Concat(starters.Values.Select(s => s.AgentConnectionId)), ctx);

        return [.. rows.Select(h => new HistoryEntryDto(
            h.Id, h.EventType, h.EventVersion, h.OccurredAt, h.AggregateVersion, h.Action, h.Channel, h.Client,
            h.UserId, h.UserId is { } userId ? names.GetValueOrDefault(userId) : null,
            h.AgentConnectionId, h.AgentConnectionId is { } agentId ? agents.GetValueOrDefault(agentId) : null,
            h.Reason, h.TraceId, h.ExecutionId,
            [.. overridden[h.ExecutionId]],
            h.CorrelationId,
            h.CausationId,
            h.CauseKind is { } kind ? new CauseDto(kind, Cause.BasisOf(kind), h.CauseName, h.CauseReference, h.CauseDueAt) : null,
            h.CausationId is { } parent ? causedBy.GetValueOrDefault(parent) : null,
            h.UserId is null && h.CorrelationId is { } chain && starters.TryGetValue(chain, out var starter)
                ? new SetOffByDto(
                    starter.UserId, names.GetValueOrDefault(starter.UserId),
                    starter.AgentConnectionId is { } startedBy ? agents.GetValueOrDefault(startedBy) : null)
                : null,
            h.Step is { } step ? JsonSerializer.Deserialize<ProcessStepDto>(step, StepJson) : null,
            settings.TryGetValue(h.ExecutionId, out var used) ? used : [],
            h.CorrelationId is { } own ? Math.Max(1, chainSizes.GetValueOrDefault(own)) : 1,
            h.CorrelationId is { } open ? unfinished.GetValueOrDefault(open) : 0,
            JsonDocument.Parse(h.Payload).RootElement.Clone()))];
    }

    /// <summary>What people call these records now, by type and id, from the types that name their records.</summary>
    public static async Task<Dictionary<(string Type, string Id), string>> NamesOfAsync(
        IReadOnlyCollection<(string Type, string Id)> records, ActionContext ctx, IEnumerable<IRecordNames> recordNames)
    {
        Dictionary<(string, string), string> found = [];
        foreach (var type in records.GroupBy(r => r.Type))
        {
            if (recordNames.FirstOrDefault(n => n.AggregateType == type.Key) is not { } source)
            {
                continue;
            }

            List<Guid> ids = [.. type.Select(r => r.Id).Distinct().Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse)];
            foreach (var (id, name) in await source.FindAsync(ctx.Db, ids, ctx.CancellationToken))
            {
                found[(type.Key, id.ToString("D"))] = name;
            }
        }

        return found;
    }

    /// <summary>The causing rows by id: in full when the caller may see them, otherwise only their id and time.</summary>
    private static async Task<Dictionary<long, CausedByDto>> CausedByAsync(
        IReadOnlyCollection<HistoryEntry> rows, ActionContext ctx, IEnumerable<IRecordNames> recordNames)
    {
        List<long> ids = [.. rows.Select(h => h.CausationId).OfType<long>().Distinct()];
        if (ids.Count == 0)
        {
            return [];
        }

        var parents = await ctx.Db.History.AsNoTracking()
            .Where(h => ids.Contains(h.Id))
            .Select(h => new { h.Id, h.EventType, h.AggregateType, h.AggregateId, h.OccurredAt })
            .ToListAsync(ctx.CancellationToken);
        var visible = await HistoryVisibility.VisibleIdsAsync(ctx, ids);
        var names = await NamesOfAsync(
            [.. parents.Where(p => visible.Contains(p.Id)).Select(p => (p.AggregateType, p.AggregateId))], ctx, recordNames);
        return parents.ToDictionary(p => p.Id, p => visible.Contains(p.Id)
            ? new CausedByDto(p.Id, false, p.EventType, p.AggregateType, p.AggregateId, names.GetValueOrDefault((p.AggregateType, p.AggregateId)), p.OccurredAt)
            : new CausedByDto(p.Id, true, null, null, null, null, p.OccurredAt));
    }

    /// <summary>What these agents are called now, also after they were disconnected.</summary>
    public static async Task<Dictionary<Guid, string>> AgentNamesAsync(IEnumerable<Guid?> connections, ActionContext ctx)
    {
        List<AgentConnectionId> ids = [.. connections.OfType<Guid>().Distinct().Select(AgentConnectionId.From)];
        return ids.Count == 0
            ? []
            : await ctx.Db.AgentConnections.AsNoTracking()
                .Where(c => ids.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id.Value, c => c.Name.Value, ctx.CancellationToken);
    }

    /// <summary>
    /// For each chain of a change the system made, the user (and their agent) whose change started it, when that change had
    /// one and the caller may see at least one record it changed.
    /// </summary>
    private static async Task<Dictionary<Guid, (Guid UserId, Guid? AgentConnectionId)>> StartersAsync(IReadOnlyCollection<HistoryEntry> rows, ActionContext ctx)
    {
        List<Guid> chains = [.. rows.Where(h => h.UserId is null).Select(h => h.CorrelationId).OfType<Guid>().Distinct()];
        if (chains.Count == 0)
        {
            return [];
        }

        // A chain's id is the execution id of the change that started it.
        var first = await ctx.Db.History.AsNoTracking()
            .Where(h => chains.Contains(h.ExecutionId) && h.UserId != null)
            .Select(h => new { h.Id, h.ExecutionId, UserId = h.UserId!.Value, h.AgentConnectionId })
            .ToListAsync(ctx.CancellationToken);
        var visible = await HistoryVisibility.VisibleIdsAsync(ctx, [.. first.Select(f => f.Id)]);
        return first.Where(f => visible.Contains(f.Id))
            .GroupBy(f => f.ExecutionId)
            .ToDictionary(g => g.Key, g => (g.First().UserId, g.First().AgentConnectionId));
    }

    /// <summary>
    /// For each chain of the page, how many changes (executes) it holds. Rows of records the caller may not see count
    /// too: the caller sees one row of the chain, and the chain itself shows the others as placeholders.
    /// </summary>
    private static async Task<Dictionary<Guid, int>> ChainSizesAsync(List<Guid> chains, ActionContext ctx)
    {
        if (chains.Count == 0)
        {
            return [];
        }

        var sizes = await ctx.Db.History.AsNoTracking()
            .Where(h => h.CorrelationId != null && chains.Contains(h.CorrelationId.Value))
            .GroupBy(h => h.CorrelationId!.Value)
            .Select(g => new { Chain = g.Key, Changes = g.Select(h => h.ExecutionId).Distinct().Count() })
            .ToListAsync(ctx.CancellationToken);
        return sizes.ToDictionary(s => s.Chain, s => s.Changes);
    }

    /// <summary>
    /// For each chain, how many runs that one of its changes planned or last moved are still open, and how many handlers
    /// of its events have not finished or gave up.
    /// </summary>
    private static async Task<Dictionary<Guid, int>> ChainUnfinishedAsync(List<Guid> chains, ActionContext ctx)
    {
        if (chains.Count == 0)
        {
            return [];
        }

        var handlers = await ctx.Db.OutboxDeliveries.AsNoTracking()
            .Where(d => d.Status != OutboxStatus.Done && d.Subscriber.StartsWith(ChainSteps.HandlerPrefix))
            .Where(d => d.HistoryEntry.CorrelationId != null && chains.Contains(d.HistoryEntry.CorrelationId.Value))
            .GroupBy(d => d.HistoryEntry.CorrelationId!.Value)
            .Select(g => new { Chain = g.Key, Steps = g.Count() })
            .ToListAsync(ctx.CancellationToken);
        var runs = await ctx.Db.ScheduledRuns.AsNoTracking()
            .Where(r => r.State == RunState.Planned || r.State == RunState.Paused || r.State == RunState.NeedsAttention)
            .Where(r => r.PlannedBy!.CorrelationId != null && chains.Contains(r.PlannedBy.CorrelationId.Value))
            .GroupBy(r => r.PlannedBy!.CorrelationId!.Value)
            .Select(g => new { Chain = g.Key, Steps = g.Count() })
            .ToListAsync(ctx.CancellationToken);
        return handlers.Concat(runs).GroupBy(s => s.Chain).ToDictionary(g => g.Key, g => g.Sum(s => s.Steps));
    }

    /// <summary>The setting values each execution read; nothing for a caller who may not read settings.</summary>
    private static async Task<Dictionary<Guid, List<SettingUseDto>>> SettingsUsedAsync(List<Guid> executions, ActionContext ctx)
    {
        if (ctx.User is { } user && !user.Can(SettingsRead))
        {
            return [];
        }

        var uses = await ctx.Db.SettingUses.AsNoTracking()
            .Where(u => executions.Contains(u.ExecutionId))
            .OrderBy(u => u.Id)
            .ToListAsync(ctx.CancellationToken);
        return uses.GroupBy(u => u.ExecutionId).ToDictionary(
            g => g.Key,
            g => g.Select(u => new SettingUseDto(u.Name, u.Value, u.Unit, u.Level, u.ScopeId, u.EntryId, u.StartsAt, u.IsDefault, u.Clamped)).ToList());
    }
}
