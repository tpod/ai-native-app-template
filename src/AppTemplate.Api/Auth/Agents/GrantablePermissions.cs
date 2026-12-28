using AppTemplate.Api.Actions;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Auth.Agents;

public enum PermissionKind
{
    /// <summary>Only shows data.</summary>
    Read,

    /// <summary>Lets the agent change something.</summary>
    Change,
}

/// <param name="Actions">The operations that need it. Empty for one that only a setting or a record type names.</param>
public sealed record GrantablePermission(string Permission, PermissionKind Kind, IReadOnlyList<string> Actions);

/// <summary>What a user can allow an agent: the permissions they have themselves, except those that only people use.</summary>
public sealed class GrantablePermissions(ActionRegistry registry, SettingCatalog settings, AppDbContext db)
{
    public IReadOnlyList<GrantablePermission> For(CurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var actions = registry.All.Where(a => !a.PeopleOnly).ToLookup(a => a.Permission, StringComparer.Ordinal);
        var peopleOnly = registry.All.Where(a => a.PeopleOnly).Select(a => a.Permission).ToHashSet(StringComparer.Ordinal);
        var changesSettings = settings.All
            .SelectMany(s => new[] { s.ChangePermission, s.ScopeChangePermission })
            .ToHashSet(StringComparer.Ordinal);
        var roots = db.Model.GetEntityTypes().Select(t => t.ClrType).Where(t => typeof(IAggregateRoot).IsAssignableFrom(t));

        return
        [
            .. KnownPermissions.From(registry, roots, settings.All)
                .Where(p => user.Can(p) && (actions.Contains(p) || !peopleOnly.Contains(p)))
                .Select(p => new GrantablePermission(
                    p,
                    changesSettings.Contains(p) || actions[p].Any(a => a.Kind == ActionKind.Mutation) ? PermissionKind.Change : PermissionKind.Read,
                    [.. actions[p].Select(a => a.Name).Order(StringComparer.Ordinal)])),
        ];
    }

    public IReadOnlySet<string> NamesFor(CurrentUser user) => For(user).Select(p => p.Permission).ToHashSet(StringComparer.Ordinal);
}
