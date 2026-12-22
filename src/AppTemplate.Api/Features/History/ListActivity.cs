using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using OneOf;

namespace AppTemplate.Api.Features.History;

/// <summary>Who made a change, from the channel it came through.</summary>
public enum MadeBy
{
    /// <summary>Someone in the web app, or another HTTP caller.</summary>
    Person,

    /// <summary>An AI agent over MCP, for the user it is signed in as.</summary>
    Agent,

    /// <summary>The app itself: a job, an import or an event handler.</summary>
    System,
}

/// <param name="AggregateType">Only these aggregate types, e.g. <c>Project</c>. Case-insensitive. Omitted: every type the caller may read.</param>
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

        var rows = Visible(ctx, types);
        if (input.MadeBy is { Count: > 0 } madeBy)
        {
            List<string> channels = [.. madeBy.Select(ChannelOf)];
            rows = rows.Where(h => channels.Contains(h.Channel));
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
        var changes = await HistoryEntryDtos.From(page, ctx);
        var known = await NamesOf(page, ctx);
        return page.Zip(changes, (row, change) => new ActivityEntryDto(
            row.AggregateType, row.AggregateId, known.GetValueOrDefault((row.AggregateType, row.AggregateId)), change)).ToList();
    }

    /// <summary>
    /// The rows of these types that the caller may see. As in <c>get_history</c>, the groups on a record's newest row
    /// decide for all of its rows, and a newest row without stored groups is only for a caller who sees every group.
    /// </summary>
    private static IQueryable<HistoryEntry> Visible(ActionContext ctx, List<Type> types)
    {
        List<string> names = [.. types.Select(t => t.Name)];
        var rows = ctx.Db.History.AsNoTracking().Where(h => names.Contains(h.AggregateType));
        if (ctx.Access.Groups is not { } groups || types.FindAll(t => typeof(IAccessGrouped).IsAssignableFrom(t)) is not { Count: > 0 } grouped)
        {
            return rows;
        }

        // Stored as "team:1 team:2". With a space around both, a group never matches a part of another one.
        List<string> groupedNames = [.. grouped.Select(t => t.Name)];
        List<string> mine = [.. groups.Select(g => $" {g.Value} ")];
        return rows.Where(h => !groupedNames.Contains(h.AggregateType)
            || ctx.Db.History.Any(newest => newest.AggregateType == h.AggregateType
                && newest.AggregateId == h.AggregateId
                && newest.AccessGroups != null
                && mine.Any(g => (" " + newest.AccessGroups + " ").Contains(g))
                && !ctx.Db.History.Any(later => later.AggregateType == h.AggregateType && later.AggregateId == h.AggregateId && later.Id > newest.Id)));
    }

    private async Task<Dictionary<(string Type, string Id), string>> NamesOf(List<HistoryEntry> rows, ActionContext ctx)
    {
        Dictionary<(string, string), string> found = [];
        foreach (var type in rows.GroupBy(h => h.AggregateType))
        {
            if (recordNames.FirstOrDefault(n => n.AggregateType == type.Key) is not { } source)
            {
                continue;
            }

            List<Guid> ids = [.. type.Select(h => h.AggregateId).Distinct().Where(id => Guid.TryParse(id, out _)).Select(Guid.Parse)];
            foreach (var (id, name) in await source.FindAsync(ctx.Db, ids, ctx.CancellationToken))
            {
                found[(type.Key, id.ToString("D"))] = name;
            }
        }

        return found;
    }

    private static string ChannelOf(MadeBy madeBy) => madeBy switch
    {
        MadeBy.Person => ActionCaller.HttpChannel,
        MadeBy.Agent => ActionCaller.McpChannel,
        _ => ActionCaller.InProcessChannel,
    };
}
