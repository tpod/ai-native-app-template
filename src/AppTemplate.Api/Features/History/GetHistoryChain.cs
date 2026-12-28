using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <param name="CorrelationId">The chain: <c>correlationId</c> from a <c>get_history</c> or <c>list_activity</c> entry.</param>
/// <param name="AfterId">Only changes with a larger id: pass the id of the last change of the previous page.</param>
/// <param name="Limit">Changes per page, 1 to 200; 50 when omitted.</param>
public sealed record GetHistoryChainInput(Guid CorrelationId, long? AfterId = null, int? Limit = null);

[Query(
    "get_history_chain",
    "One chain of causes, across records: whether it is over, what comes next, and every change in it, oldest first. Pass correlationId from a get_history or list_activity entry. "
    + "status covers the whole chain: state is needs_attention (a person has to decide), working (an event handler has not finished), waiting (a run is planned, nextAction at nextAt), paused or finished. "
    + "changes holds the change a person or an agent made, and what event handlers, planned runs and jobs did because of it. A change is everything one execute did: entries are its events, causedBy is the executionId of the change that led to it, "
    + "and steps is what it set off that is not a change, or not yet, such as a planned run with its date. A run that was called off or moved names in endedBy the change that did it, with the correlationId of the chain where that happened. "
    + "Changes and steps the caller may not see are placeholders with hidden = true; status is null and changes is empty when the caller can see nothing of the chain. Page with afterId: the id of the last change.",
    Permission = "history.read")]
public sealed class GetHistoryChain(IEnumerable<IRecordNames> recordNames) : IQuery<GetHistoryChainInput, ChainDto>
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public async Task<OneOf<ChainDto>> Run(GetHistoryChainInput input, ActionContext ctx)
    {
        var id = input.CorrelationId;
        var afterId = input.AfterId ?? 0;
        var chain = ChainRows(id, ctx);

        var page = await chain
            .GroupBy(h => h.ExecutionId)
            .Select(g => new { ExecutionId = g.Key, Id = g.Min(h => h.Id) })
            .Where(g => g.Id > afterId)
            .OrderBy(g => g.Id)
            .Take(input.Limit ?? DefaultLimit)
            .ToListAsync(ctx.CancellationToken);
        List<Guid> executions = [.. page.Select(p => p.ExecutionId)];
        var rows = await chain.Where(h => executions.Contains(h.ExecutionId)).OrderBy(h => h.Id).ToListAsync(ctx.CancellationToken);

        var visible = await HistoryVisibility.VisibleIdsAsync(ctx, [.. rows.Select(h => h.Id)]);
        if (visible.Count == 0 && !await HistoryVisibility.Visible(ctx, chain).AnyAsync(ctx.CancellationToken))
        {
            // Not even that the chain exists is shown to a caller who may see none of it. A caller who may see some of
            // it gets a page of placeholders, which stays full so that they know to ask for the next one.
            return new ChainDto(null, []);
        }

        var steps = await ChainSteps.FindAsync(id, ctx);
        var parents = await ExecutionsOfAsync([.. rows.Select(h => h.CausationId).OfType<long>().Distinct()], ctx);
        var shown = rows.Where(h => visible.Contains(h.Id)).ToList();
        var entries = (await HistoryEntryDtos.From(shown, ctx, recordNames)).ToDictionary(c => c.Id);
        var names = await HistoryEntryDtos.NamesOfAsync([.. shown.Select(h => (h.AggregateType, h.AggregateId))], ctx, recordNames);
        var status = await StatusAsync(chain, [.. steps.SelectMany(s => s)], ctx);
        return new ChainDto(status, [.. rows.GroupBy(h => h.ExecutionId).Select(change => ToDto([.. change]))]);

        ChainChangeDto ToDto(List<HistoryEntry> change)
        {
            var first = change[0];
            List<ChainEntryDto> seen = [.. change.Where(h => visible.Contains(h.Id)).Select(h => new ChainEntryDto(
                h.AggregateType, h.AggregateId, names.GetValueOrDefault((h.AggregateType, h.AggregateId)), entries[h.Id]))];
            return new ChainChangeDto(
                first.Id,
                first.ExecutionId,
                first.CausationId is { } parent && parents.TryGetValue(parent, out var causedBy) ? causedBy : null,
                first.OccurredAt,
                Hidden: seen.Count == 0,
                HiddenEntries: change.Count - seen.Count,
                seen,
                [.. steps[first.ExecutionId]]);
        }
    }

    /// <summary>The rows of a chain. One that starts at a row from before causes were recorded has that row's execution id as its id.</summary>
    internal static IQueryable<HistoryEntry> ChainRows(Guid id, ActionContext ctx)
        => ctx.Db.History.AsNoTracking().Where(h => h.CorrelationId == id || h.ExecutionId == id);

    private static async Task<ChainStatusDto> StatusAsync(IQueryable<HistoryEntry> chain, List<ChainStepDto> steps, ActionContext ctx)
    {
        var ct = ctx.CancellationToken;
        var visible = HistoryVisibility.Visible(ctx, chain);
        var changes = await chain.Select(h => h.ExecutionId).Distinct().CountAsync(ct);
        var seen = await visible.Select(h => h.ExecutionId).Distinct().CountAsync(ct);
        var records = await visible.Select(h => new { h.AggregateType, h.AggregateId }).Distinct().CountAsync(ct);

        // By id, not by time: ids are the order of history, and SQLite cannot sort a moment.
        var startedAt = await chain.OrderBy(h => h.Id).Select(h => h.OccurredAt).FirstAsync(ct);
        var lastChangeAt = await chain.OrderByDescending(h => h.Id).Select(h => h.OccurredAt).FirstAsync(ct);
        var (state, openSteps, nextAction, nextAt) = ChainStatus.Of(steps);
        return new ChainStatusDto(state, openSteps, nextAction, nextAt, changes, changes - seen, records, startedAt, lastChangeAt);
    }

    private static async Task<Dictionary<long, Guid>> ExecutionsOfAsync(List<long> ids, ActionContext ctx)
        => await ctx.Db.History.AsNoTracking()
            .Where(h => ids.Contains(h.Id))
            .Select(h => new { h.Id, h.ExecutionId })
            .ToDictionaryAsync(h => h.Id, h => h.ExecutionId, ctx.CancellationToken);
}
