using System.Linq.Expressions;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.History;

/// <summary>
/// Which history rows a caller may see, the same for every reader that spans records: the type's
/// <see cref="ReadPermissionAttribute"/> and, for an <see cref="IAccessGrouped"/> type, the groups on the record's newest
/// row. A newest row without stored groups is only for a caller who sees every group.
/// </summary>
internal static class HistoryVisibility
{
    /// <summary>The rows of <paramref name="rows"/> that the caller may see, among every type it may read.</summary>
    public static IQueryable<HistoryEntry> Visible(ActionContext ctx, IQueryable<HistoryEntry> rows)
        => Visible(ctx, rows, AggregateTypes.AllReadable(ctx));

    /// <summary>The rows of <paramref name="rows"/> of these types that the caller may see.</summary>
    public static IQueryable<HistoryEntry> Visible(ActionContext ctx, IQueryable<HistoryEntry> rows, List<Type> types)
        => Visible(ctx, rows, types, h => h.AggregateType, h => h.AggregateId);

    /// <summary>The same for rows that are about a record: those whose record is of these types and visible to the caller.</summary>
    /// <param name="typeOf">The type of the record a row is about, as history stores it.</param>
    /// <param name="idOf">The id of that record, as history stores it.</param>
    public static IQueryable<T> Visible<T>(
        ActionContext ctx, IQueryable<T> rows, List<Type> types, Expression<Func<T, string>> typeOf, Expression<Func<T, string>> idOf)
    {
        List<string> names = [.. types.Select(t => t.Name)];
        rows = rows.Where(About(typeOf, idOf, (type, _) => names.Contains(type)));
        if (ctx.Access.Groups is not { } groups || types.FindAll(t => typeof(IAccessGrouped).IsAssignableFrom(t)) is not { Count: > 0 } grouped)
        {
            return rows;
        }

        // Stored as "team:1 team:2". With a space around both, a group never matches a part of another one.
        List<string> groupedNames = [.. grouped.Select(t => t.Name)];
        List<string> mine = [.. groups.Select(g => $" {g.Value} ")];
        var all = ctx.Db.History;
        return rows.Where(About(typeOf, idOf, (type, id) => !groupedNames.Contains(type)
            || all.Any(newest => newest.AggregateType == type
                && newest.AggregateId == id
                && newest.AccessGroups != null
                && mine.Any(g => (" " + newest.AccessGroups + " ").Contains(g))
                && !all.Any(later => later.AggregateType == type && later.AggregateId == id && later.Id > newest.Id))));
    }

    /// <summary>A test of a record's type and id, as one of the row that is about it.</summary>
    private static Expression<Func<T, bool>> About<T>(
        Expression<Func<T, string>> typeOf, Expression<Func<T, string>> idOf, Expression<Func<string, string, bool>> test)
    {
        var row = typeOf.Parameters[0];
        var body = new ParameterReplacer(test.Parameters[0], typeOf.Body).Visit(test.Body);
        body = new ParameterReplacer(test.Parameters[1], ParameterReplacer.Replace(idOf, row)).Visit(body);
        return Expression.Lambda<Func<T, bool>>(body, row);
    }

    /// <summary>The ids among <paramref name="ids"/> of rows the caller may see.</summary>
    public static async Task<HashSet<long>> VisibleIdsAsync(ActionContext ctx, IReadOnlyCollection<long> ids)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        List<long> wanted = [.. ids];
        var visible = await Visible(ctx, ctx.Db.History.AsNoTracking().Where(h => wanted.Contains(h.Id)))
            .Select(h => h.Id)
            .ToListAsync(ctx.CancellationToken);
        return [.. visible];
    }
}
