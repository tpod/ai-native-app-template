using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>
/// A record's access groups as history stores them: each group once, sorted, separated by a space. A group never holds a
/// space. Empty means a record without groups; null, in history, a type without access groups.
/// </summary>
public static class AccessGroupList
{
    public static string Format(IEnumerable<AccessGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return string.Join(' ', groups.Select(g => g.Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    public static IEnumerable<AccessGroup> Parse(string groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return groups.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(AccessGroup.FromTrusted);
    }
}
