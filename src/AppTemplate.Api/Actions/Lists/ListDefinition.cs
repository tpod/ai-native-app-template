using System.Linq.Expressions;
using System.Text.Json;
using AppTemplate.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Actions.Lists;

/// <summary>Starts the definition of a server-side list. Keep the result in a static field of the query.</summary>
public static class ListDefinition
{
    /// <param name="id">The row's id. It ends every sort, so rows with equal values keep one order across pages.</param>
    public static ListDefinitionBuilder<T, TInput, TSort> For<T, TInput, TSort>(Expression<Func<T, object>> id)
        where T : class
        where TInput : IListInput<TSort>
        where TSort : struct, Enum
        => new(id);
}

/// <summary>Declares what a list can be searched, filtered and sorted by.</summary>
public sealed class ListDefinitionBuilder<T, TInput, TSort>
    where T : class
    where TInput : IListInput<TSort>
    where TSort : struct, Enum
{
    private readonly Expression<Func<T, object>> _id;
    private readonly List<Expression<Func<T, object>>> _searched = [];
    private readonly List<ListFilter<T, TInput>> _filters = [];
    private readonly List<ListSort<T, TSort>> _sorts = [];

    internal ListDefinitionBuilder(Expression<Func<T, object>> id) => _id = id;

    /// <summary>The text columns <c>search</c> looks in. A row matches when any of them contains the text.</summary>
    public ListDefinitionBuilder<T, TInput, TSort> Search(params Expression<Func<T, object>>[] fields)
    {
        _searched.AddRange(fields);
        return this;
    }

    /// <summary>Keeps rows whose value is one of the chosen ones.</summary>
    /// <param name="values">The input property. Its name is also the filter's name in <see cref="Page{TRow}.Counts"/>.</param>
    public ListDefinitionBuilder<T, TInput, TSort> Filter<TValue>(
        Expression<Func<TInput, IReadOnlyList<TValue>?>> values, Expression<Func<T, TValue>> column)
        where TValue : struct, Enum
    {
        _filters.Add(new ColumnFilter<T, TInput, TValue>(values, column));
        return this;
    }

    /// <summary>Keeps rows that hold at least one of the chosen values, such as a user's roles.</summary>
    /// <param name="values">The input property. Its name is also the filter's name in <see cref="Page{TRow}.Counts"/>.</param>
    /// <param name="column">The row's values. A row must hold each value at most once, or it counts twice under that option.</param>
    public ListDefinitionBuilder<T, TInput, TSort> FilterAny<TValue>(
        Expression<Func<TInput, IReadOnlyList<TValue>?>> values, Expression<Func<T, IEnumerable<TValue>>> column)
        where TValue : struct, Enum
    {
        _filters.Add(new CollectionFilter<T, TInput, TValue>(values, column));
        return this;
    }

    /// <summary>As the other overload, with one more option for the rows that hold no value at all, such as users without a role.</summary>
    /// <param name="values">The input property. Its name is also the filter's name in <see cref="Page{TRow}.Counts"/>.</param>
    /// <param name="column">The row's values. A row must hold each value at most once, or it counts twice under that option.</param>
    /// <param name="none">The option for rows without a value. The other members of <typeparamref name="TOption"/> are those of <typeparamref name="TValue"/>, by name.</param>
    /// <exception cref="InvalidOperationException">The members differ, as when a value was added to one enum only.</exception>
    public ListDefinitionBuilder<T, TInput, TSort> FilterAny<TOption, TValue>(
        Expression<Func<TInput, IReadOnlyList<TOption>?>> values, Expression<Func<T, IEnumerable<TValue>>> column, TOption none)
        where TOption : struct, Enum
        where TValue : struct, Enum
    {
        var options = Enum.GetNames<TOption>().Where(name => name != none.ToString()).ToHashSet(StringComparer.Ordinal);
        options.SymmetricExceptWith(Enum.GetNames<TValue>());
        if (options.Count > 0)
        {
            throw new InvalidOperationException(
                $"{typeof(TOption).Name} must have the members of {typeof(TValue).Name} and {none}. These are in one of them only: {string.Join(", ", options)}.");
        }

        _filters.Add(new CollectionOrNoneFilter<T, TInput, TOption, TValue>(values, column, none));
        return this;
    }

    /// <summary>What to order by for one member of <typeparamref name="TSort"/>. The first one declared is the default.</summary>
    /// <remarks>For a key that can be null use <see cref="SortNullsLast{TKey}"/>: Postgres and SQLite place nulls differently.</remarks>
    public ListDefinitionBuilder<T, TInput, TSort> Sort<TKey>(TSort sort, Expression<Func<T, TKey>> key)
    {
        _sorts.Add(new ListSort<T, TSort>(
            sort, (rows, descending) => descending ? rows.OrderByDescending(key) : rows.OrderBy(key)));
        return this;
    }

    /// <summary>As <see cref="Sort{TKey}"/>, for a key that can be null, such as a deadline. Rows without it come last in both directions.</summary>
    public ListDefinitionBuilder<T, TInput, TSort> SortNullsLast<TKey>(TSort sort, Expression<Func<T, TKey?>> key) where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(key);
        var isNull = Expression.Lambda<Func<T, bool>>(Expression.Equal(key.Body, Expression.Constant(null, typeof(TKey?))), key.Parameters);
        _sorts.Add(new ListSort<T, TSort>(
            sort, (rows, descending) => descending ? rows.OrderBy(isNull).ThenByDescending(key) : rows.OrderBy(isNull).ThenBy(key)));
        return this;
    }

    /// <summary>Checks the definition, so that a mistake fails a test and not one caller's request.</summary>
    /// <exception cref="InvalidOperationException">A sort is missing or declared twice, or a filter is declared twice.</exception>
    public ListDefinition<T, TInput, TSort> Build()
    {
        var missing = Enum.GetValues<TSort>().Except(_sorts.Select(s => s.Sort)).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"{typeof(TSort).Name} has members without a Sort(...): {string.Join(", ", missing)}.");
        }

        RequireUnique("sort", _sorts.Select(s => s.Sort.ToString()));
        RequireUnique("filter", _filters.Select(f => f.Name));
        return new ListDefinition<T, TInput, TSort>(_id, [.. _searched], [.. _filters], [.. _sorts]);
    }

    private static void RequireUnique(string what, IEnumerable<string> names)
    {
        if (names.GroupBy(n => n, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            throw new InvalidOperationException($"The {what} {twice.Key} is declared twice.");
        }
    }
}

/// <summary>A server-side list: pages, searches, filters, sorts and counts rows the same way for every query.</summary>
public sealed class ListDefinition<T, TInput, TSort>
    where T : class
    where TInput : IListInput<TSort>
    where TSort : struct, Enum
{
    private readonly Expression<Func<T, object>> _id;
    private readonly IReadOnlyList<Expression<Func<T, object>>> _searched;
    private readonly IReadOnlyList<ListFilter<T, TInput>> _filters;
    private readonly IReadOnlyList<ListSort<T, TSort>> _sorts;

    internal ListDefinition(
        Expression<Func<T, object>> id,
        IReadOnlyList<Expression<Func<T, object>>> searched,
        IReadOnlyList<ListFilter<T, TInput>> filters,
        IReadOnlyList<ListSort<T, TSort>> sorts)
    {
        _id = id;
        _searched = searched;
        _filters = filters;
        _sorts = sorts;
    }

    /// <summary>Reads the page the input asks for. The input is already validated.</summary>
    /// <param name="source">
    /// The rows the caller may see: for a type with access groups, <c>.VisibleTo(ctx)</c>. The items, the total and the
    /// counts all follow it. Conditions that need no count, such as a date range, are a <c>Where</c> on it.
    /// </param>
    /// <param name="row">What the query returns for one row.</param>
    /// <remarks>Rows, total and counts are separate statements, so a change in between can make them differ by a row.</remarks>
    public async Task<Page<TRow>> ToPage<TRow>(IQueryable<T> source, TInput input, Expression<Func<T, TRow>> row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(row);

        var searched = input.Search?.Trim() is { Length: > 0 } search && _searched.Count > 0 ? source.WhereContains(search, _searched) : source;
        var matching = Filtered(searched, input, except: null);
        var pageSize = input.PageSize ?? ListLimits.DefaultPageSize;

        var total = await matching.CountAsync(ct);
        var items = await Sorted(matching, input)
            .Skip(((input.Page ?? 1) - 1) * pageSize)
            .Take(pageSize)
            .Select(row)
            .ToListAsync(ct);
        return new Page<TRow>(items, total, input.IncludeCounts == true ? await CountOptions(searched, input, ct) : null);
    }

    private IQueryable<T> Filtered(IQueryable<T> rows, TInput input, ListFilter<T, TInput>? except)
        => _filters.Where(f => f != except).Aggregate(rows, (current, filter) => filter.Apply(current, input));

    private IOrderedQueryable<T> Sorted(IQueryable<T> rows, TInput input)
    {
        var sort = input.Sort is { } chosen ? _sorts.Single(s => EqualityComparer<TSort>.Default.Equals(s.Sort, chosen)) : _sorts[0];
        return sort.Apply(rows, input.Descending == true).ThenBy(_id);
    }

    private async Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>> CountOptions(
        IQueryable<T> searched, TInput input, CancellationToken ct)
    {
        Dictionary<string, IReadOnlyDictionary<string, int>> counts = [];
        foreach (var filter in _filters)
        {
            // Without its own filter: an option says how many rows choosing it would give.
            counts[filter.Name] = await filter.CountOptions(Filtered(searched, input, except: filter), ct);
        }

        return counts;
    }
}

internal sealed record ListSort<T, TSort>(TSort Sort, Func<IQueryable<T>, bool, IOrderedQueryable<T>> Apply);

internal abstract class ListFilter<T, TInput>(string name)
{
    /// <summary>The input property's name as it is in JSON.</summary>
    public string Name { get; } = name;

    public abstract IQueryable<T> Apply(IQueryable<T> rows, TInput input);

    /// <summary>The number of rows per option, including the options without rows.</summary>
    public abstract Task<IReadOnlyDictionary<string, int>> CountOptions(IQueryable<T> rows, CancellationToken ct);
}

internal abstract class EnumFilter<T, TInput, TValue>(Expression<Func<TInput, IReadOnlyList<TValue>?>> values)
    : ListFilter<T, TInput>(NameOf(values))
    where TValue : struct, Enum
{
    private readonly Func<TInput, IReadOnlyList<TValue>?> _values = values.Compile();

    public override IQueryable<T> Apply(IQueryable<T> rows, TInput input)
        => _values(input) is { Count: > 0 } chosen ? rows.Where(Matches([.. chosen.Distinct()])) : rows;

    public override async Task<IReadOnlyDictionary<string, int>> CountOptions(IQueryable<T> rows, CancellationToken ct)
    {
        var found = await Count(rows, ct);
        return Enum.GetValues<TValue>().ToDictionary(
            v => JsonNamingPolicy.SnakeCaseLower.ConvertName(v.ToString()), v => found.GetValueOrDefault(v));
    }

    protected abstract Expression<Func<T, bool>> Matches(List<TValue> chosen);

    /// <summary>The number of rows per option; options without rows may be left out.</summary>
    protected abstract Task<Dictionary<TValue, int>> Count(IQueryable<T> rows, CancellationToken ct);

    protected static Task<Dictionary<TKey, int>> CountEach<TKey>(IQueryable<TKey> values, CancellationToken ct) where TKey : struct, Enum
        => values.GroupBy(v => v).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);

    /// <summary><paramref name="test"/> of the row's <paramref name="column"/>, as one lambda that EF can translate.</summary>
    protected static Expression<Func<T, bool>> Test<TColumn>(Expression<Func<T, TColumn>> column, Expression<Func<TColumn, bool>> test)
        => Expression.Lambda<Func<T, bool>>(ParameterReplacer.Replace(test, column.Body), column.Parameters);

    private static string NameOf(Expression<Func<TInput, IReadOnlyList<TValue>?>> values)
        => values.Body is MemberExpression { Expression: ParameterExpression } member
            ? JsonNamingPolicy.CamelCase.ConvertName(member.Member.Name)
            : throw new ArgumentException("Name one property of the input, such as i => i.Status.", nameof(values));
}

internal sealed class ColumnFilter<T, TInput, TValue>(
    Expression<Func<TInput, IReadOnlyList<TValue>?>> values, Expression<Func<T, TValue>> column) : EnumFilter<T, TInput, TValue>(values)
    where TValue : struct, Enum
{
    protected override Expression<Func<T, bool>> Matches(List<TValue> chosen) => Test(column, value => chosen.Contains(value));

    protected override Task<Dictionary<TValue, int>> Count(IQueryable<T> rows, CancellationToken ct) => CountEach(rows.Select(column), ct);
}

internal sealed class CollectionFilter<T, TInput, TValue>(
    Expression<Func<TInput, IReadOnlyList<TValue>?>> values, Expression<Func<T, IEnumerable<TValue>>> column) : EnumFilter<T, TInput, TValue>(values)
    where TValue : struct, Enum
{
    // Any, not a join: a row that holds two of the chosen values is still one row.
    protected override Expression<Func<T, bool>> Matches(List<TValue> chosen) => Test(column, held => held.Any(value => chosen.Contains(value)));

    protected override Task<Dictionary<TValue, int>> Count(IQueryable<T> rows, CancellationToken ct) => CountEach(rows.SelectMany(column), ct);
}

/// <summary>A <see cref="CollectionFilter{T,TInput,TValue}"/> whose option <paramref name="none"/> stands for rows without a value.</summary>
internal sealed class CollectionOrNoneFilter<T, TInput, TOption, TValue>(
    Expression<Func<TInput, IReadOnlyList<TOption>?>> values, Expression<Func<T, IEnumerable<TValue>>> column, TOption none)
    : EnumFilter<T, TInput, TOption>(values)
    where TOption : struct, Enum
    where TValue : struct, Enum
{
    protected override Expression<Func<T, bool>> Matches(List<TOption> chosen)
    {
        var values = chosen.Where(option => !IsNone(option)).Select(option => Enum.Parse<TValue>(option.ToString())).ToList();
        return chosen.Exists(IsNone)
            ? Test(column, held => !held.Any() || held.Any(value => values.Contains(value)))
            : Test(column, held => held.Any(value => values.Contains(value)));
    }

    protected override async Task<Dictionary<TOption, int>> Count(IQueryable<T> rows, CancellationToken ct)
    {
        var held = await CountEach(rows.SelectMany(column), ct);
        var counts = held.ToDictionary(c => Enum.Parse<TOption>(c.Key.ToString()), c => c.Value);
        counts[none] = await rows.CountAsync(Test(column, values => !values.Any()), ct);
        return counts;
    }

    private bool IsNone(TOption option) => EqualityComparer<TOption>.Default.Equals(option, none);
}
