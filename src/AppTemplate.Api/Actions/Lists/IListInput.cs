namespace AppTemplate.Api.Actions.Lists;

/// <summary>Limits of every paged list.</summary>
public static class ListLimits
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;

    /// <summary>Far beyond any real list; it keeps the offset from overflowing.</summary>
    public const int MaxPage = 1_000_000;

    public const int MaxSearchLength = 200;
}

/// <summary>
/// What every paged query accepts beside its own filters. Each is an optional parameter of the input record, with
/// <c>null</c> as its default. The validator derives from <see cref="ListInputValidator{TInput,TSort}"/>.
/// </summary>
/// <typeparam name="TSort">What the list can be sorted by, named after the row's fields. The first one the definition declares is the default.</typeparam>
public interface IListInput<TSort> where TSort : struct, Enum
{
    /// <summary>From 1; 1 when omitted.</summary>
    int? Page { get; }

    /// <summary>1 to <see cref="ListLimits.MaxPageSize"/>; <see cref="ListLimits.DefaultPageSize"/> when omitted.</summary>
    int? PageSize { get; }

    /// <summary>Text to find, ignoring case and the spaces around it. Blank means no search.</summary>
    string? Search { get; }

    TSort? Sort { get; }

    /// <summary>Reverses the sort.</summary>
    bool? Descending { get; }

    /// <summary>Adds <see cref="Page{TRow}.Counts"/>, which costs one more statement per filter.</summary>
    bool? IncludeCounts { get; }
}
