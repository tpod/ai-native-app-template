using System.Reflection;
using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth;

/// <summary>The app's permissions are whatever its actions and aggregate roots declare; there is no separate list to maintain.</summary>
public static class KnownPermissions
{
    /// <summary>Every action's permission plus every root's <see cref="ReadPermissionAttribute"/>, sorted and distinct.</summary>
    public static IReadOnlyList<string> From(ActionRegistry registry, IEnumerable<Type> aggregateRoots)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return
        [
            .. registry.All.Select(a => a.Permission)
                .Concat(aggregateRoots.Select(t => t.GetCustomAttribute<ReadPermissionAttribute>()?.Permission).OfType<string>())
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }
}
