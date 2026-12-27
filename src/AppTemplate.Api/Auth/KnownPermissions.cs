using System.Reflection;
using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Auth;

/// <summary>The app's permissions are whatever its actions, aggregate roots and settings declare; there is no separate list to maintain.</summary>
public static class KnownPermissions
{
    /// <summary>
    /// Every action's permission, every root's <see cref="ReadPermissionAttribute"/> and the permissions to change each
    /// setting, sorted and distinct.
    /// </summary>
    public static IReadOnlyList<string> From(ActionRegistry registry, IEnumerable<Type> aggregateRoots, IEnumerable<ISetting> settings)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return
        [
            .. registry.All.Select(a => a.Permission)
                .Concat(settings.SelectMany(s => new[] { s.ChangePermission, s.ScopeChangePermission }))
                .Concat(aggregateRoots.Select(t => t.GetCustomAttribute<ReadPermissionAttribute>()?.Permission).OfType<string>())
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }
}
