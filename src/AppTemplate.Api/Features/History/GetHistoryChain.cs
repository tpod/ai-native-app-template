using AppTemplate.Api.Actions;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <param name="CorrelationId">The chain: <c>correlationId</c> from a <c>get_history</c> or <c>list_activity</c> entry.</param>
/// <param name="AfterId">Only entries with a larger id: pass the last id of the previous page.</param>
/// <param name="Limit">Entries per page, 1 to 200; 50 when omitted.</param>
public sealed record GetHistoryChainInput(Guid CorrelationId, long? AfterId = null, int? Limit = null);

/// <summary>One change in a chain. When the caller may not see its record, only its id, cause link and time are given.</summary>
/// <param name="CausationId">The id of the entry that caused this one; null at the start of the chain.</param>
/// <param name="Hidden">True when the caller may not see this record; the fields below are then null.</param>
/// <param name="RecordName">What people call the record now, when its type names its records.</param>
/// <param name="Change">The same entry as <c>get_history</c> returns.</param>
public sealed record ChainEntryDto(
    long Id, long? CausationId, DateTimeOffset OccurredAt, bool Hidden, string? AggregateType, string? AggregateId, string? RecordName, HistoryEntryDto? Change);

[Query(
    "get_history_chain",
    "Every change in one chain of causes, across records, oldest first: the change a person or an agent made, and what event handlers and jobs did because of it. Pass correlationId from a get_history or list_activity entry. causationId links each entry to the one that caused it. Entries the caller may not see are placeholders with hidden = true; a chain the caller can see nothing of is empty. Page with afterId: the id of the last entry.",
    Permission = "history.read")]
public sealed class GetHistoryChain(IEnumerable<IRecordNames> recordNames) : IQuery<GetHistoryChainInput, IReadOnlyList<ChainEntryDto>>
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public async Task<OneOf<IReadOnlyList<ChainEntryDto>>> Run(GetHistoryChainInput input, ActionContext ctx)
    {
        var id = input.CorrelationId;
        var afterId = input.AfterId ?? 0;

        // A chain that starts at a row from before causes were recorded has that row's execution id as its id.
        var rows = await ctx.Db.History.AsNoTracking()
            .Where(h => (h.CorrelationId == id || h.ExecutionId == id) && h.Id > afterId)
            .OrderBy(h => h.Id)
            .Take(input.Limit ?? DefaultLimit)
            .ToListAsync(ctx.CancellationToken);

        var visible = await HistoryVisibility.VisibleIdsAsync(ctx, [.. rows.Select(h => h.Id)]);
        if (visible.Count == 0 && !await SeesAnyOfAsync(id, ctx))
        {
            // Not even that the chain exists is shown to a caller who may see none of it. A caller who may see some of
            // it gets a page of placeholders, which stays full so that they know to ask for the next one.
            return new List<ChainEntryDto>();
        }

        var shown = rows.Where(h => visible.Contains(h.Id)).ToList();
        var changes = (await HistoryEntryDtos.From(shown, ctx, recordNames)).ToDictionary(c => c.Id);
        var names = await HistoryEntryDtos.NamesOfAsync([.. shown.Select(h => (h.AggregateType, h.AggregateId))], ctx, recordNames);
        return rows.Select(h => visible.Contains(h.Id)
            ? new ChainEntryDto(h.Id, h.CausationId, h.OccurredAt, false, h.AggregateType, h.AggregateId, names.GetValueOrDefault((h.AggregateType, h.AggregateId)), changes[h.Id])
            : new ChainEntryDto(h.Id, h.CausationId, h.OccurredAt, true, null, null, null, null)).ToList();
    }

    private static async Task<bool> SeesAnyOfAsync(Guid id, ActionContext ctx)
    {
        var ids = await ctx.Db.History.AsNoTracking()
            .Where(h => h.CorrelationId == id || h.ExecutionId == id)
            .Select(h => h.Id)
            .ToListAsync(ctx.CancellationToken);
        return ids.Count > 0 && (await HistoryVisibility.VisibleIdsAsync(ctx, ids)).Count > 0;
    }
}
