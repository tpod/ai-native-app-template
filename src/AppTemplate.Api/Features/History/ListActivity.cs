using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <summary>Who made a change, from the channel it came through and the agent it named.</summary>
public enum MadeBy
{
    /// <summary>Someone in the web app, or another HTTP caller without an agent's token.</summary>
    Person,

    /// <summary>An AI agent for its user: over MCP, or with its token on any channel.</summary>
    Agent,

    /// <summary>The app itself: a job, an import or an event handler.</summary>
    System,
}

/// <param name="AggregateType">Only these aggregate types, e.g. <c>User</c>. Case-insensitive. Omitted: every type the caller may read.</param>
/// <param name="MadeBy">Only changes made by any of these.</param>
/// <param name="UserName">Only changes by users whose name contains this text.</param>
/// <param name="Limit">Entries per page, 1 to 200; 50 when omitted.</param>
/// <param name="BeforeId">Page back: only entries with a smaller change id than this.</param>
public sealed record ListActivityInput(
    IReadOnlyList<string>? AggregateType = null,
    IReadOnlyList<MadeBy>? MadeBy = null,
    string? UserName = null,
    int? Limit = null,
    long? BeforeId = null);

/// <param name="RecordName">What people call the record now. Null when it is gone or its type has no names.</param>
/// <param name="Change">The same entry as <c>get_history</c> returns.</param>
public sealed record ActivityEntryDto(string AggregateType, string AggregateId, string? RecordName, HistoryEntryDto Change);

[Query(
    "list_activity",
    "The newest changes to every record the caller may read, by people, agents and the system, newest first. Use it to see what happened lately; get_history has the whole history of one record. Filter with aggregateType, madeBy (person, agent or system) and userName. Page back with beforeId: the change.id of the last entry.",
    Permission = "history.read")]
public sealed class ListActivity(IEnumerable<IRecordNames> recordNames) : IQuery<ListActivityInput, IReadOnlyList<ActivityEntryDto>>
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    public async Task<OneOf<IReadOnlyList<ActivityEntryDto>, UnknownAggregateType, AuthForbidden>> Run(ListActivityInput input, ActionContext ctx)
    {
        List<Type> types = [];
        if (input.AggregateType is { Count: > 0 } names)
        {
            foreach (var name in names)
            {
                if (!AggregateTypes.FindReadable(ctx, name).TryPickT0(out var type, out var error))
                {
                    return error.Match<OneOf<IReadOnlyList<ActivityEntryDto>, UnknownAggregateType, AuthForbidden>>(unknown => unknown, forbidden => forbidden);
                }

                types.Add(type);
            }
        }
        else
        {
            types = AggregateTypes.AllReadable(ctx);
        }

        var rows = HistoryVisibility.Visible(ctx, ctx.Db.History.AsNoTracking(), types);
        if (input.MadeBy is { Count: > 0 } madeBy)
        {
            var (person, agent, system) = (madeBy.Contains(MadeBy.Person), madeBy.Contains(MadeBy.Agent), madeBy.Contains(MadeBy.System));
            rows = rows.Where(h =>
                (person && h.Channel == ActionCaller.HttpChannel && h.AgentConnectionId == null)
                || (agent && (h.Channel == ActionCaller.McpChannel || h.AgentConnectionId != null))
                || (system && h.Channel == ActionCaller.InProcessChannel));
        }

        if (input.UserName?.Trim() is { Length: > 0 } userName)
        {
            var found = await ctx.Db.Users.AsNoTracking().WhereContains(userName, [u => u.Name]).Select(u => u.Id).ToListAsync(ctx.CancellationToken);
            List<Guid?> users = [.. found.Select(id => (Guid?)id.Value)];
            rows = rows.Where(h => users.Contains(h.UserId));
        }

        if (input.BeforeId is { } beforeId)
        {
            rows = rows.Where(h => h.Id < beforeId);
        }

        var page = await rows.OrderByDescending(h => h.Id).Take(input.Limit ?? DefaultLimit).ToListAsync(ctx.CancellationToken);
        var changes = await HistoryEntryDtos.From(page, ctx, recordNames);
        var known = await HistoryEntryDtos.NamesOfAsync([.. page.Select(h => (h.AggregateType, h.AggregateId))], ctx, recordNames);
        return page.Zip(changes, (row, change) => new ActivityEntryDto(
            row.AggregateType, row.AggregateId, known.GetValueOrDefault((row.AggregateType, row.AggregateId)), change)).ToList();
    }
}
