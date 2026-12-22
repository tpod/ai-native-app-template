namespace AppTemplate.Api.Actions.Lists;

/// <summary>One page of a list. A page beyond the last has no items and the real total.</summary>
/// <param name="Total">The rows that match the search and the filters, on all pages.</param>
/// <param name="Counts">
/// Per filter, how many rows each option would give: <c>{ "status": { "active": 120, "archived": 12 } }</c>. An option's
/// count follows the search and the other filters, but not its own filter. Null unless the caller asks for it.
/// </param>
public sealed record Page<TRow>(
    IReadOnlyList<TRow> Items,
    int Total,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? Counts);
