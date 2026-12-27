using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Api.Features.Settings;

/// <summary>Finds settings, levels and scopes for the setting actions and queries.</summary>
public sealed class SettingLookup(SettingCatalog catalog, SettingLevelScopes levels)
{
    public ISetting? Find(string name) => catalog.Find(name);

    /// <summary>
    /// The setting and, for a specific level, its scope. The scope must be declared for the setting, registered, and
    /// visible to the caller; a hidden scope answers as a missing one.
    /// </summary>
    public async Task<OneOf<(ISetting Setting, SettingScope? Scope), SettingNotFound, SettingLevelNotAllowed, SettingScopeNotFound>> Resolve(
        string name, string? level, Guid? scopeId, ActionContext ctx)
    {
        if (catalog.Find(name) is not { } setting)
        {
            return new SettingNotFound(name);
        }

        var levelName = string.IsNullOrEmpty(level) ? SettingLevel.Standard.Name : level;
        if (levelName == SettingLevel.Standard.Name)
        {
            return (setting, null);
        }

        if (!setting.Allows(levelName) || levels.Find(levelName) is not { } scopes)
        {
            return new SettingLevelNotAllowed(name, levelName, [SettingLevel.Standard.Name, .. setting.Levels.Select(l => l.Name)]);
        }

        var id = scopeId ?? Guid.Empty;
        return await scopes.IsVisible(id, ctx) ? (setting, new SettingScope(scopes.Level, id)) : new SettingScopeNotFound(levelName, id);
    }

    /// <summary>
    /// Whether the caller may change this value: the permission the setting names, then, for a scope they may see, the
    /// level's own answer. The system may change every setting.
    /// </summary>
    /// <param name="setting">Null for a stored setting the code no longer declares; it needs <see cref="SettingPermissions.Manage"/>.</param>
    public async Task<OneOf<Success, AuthForbidden, AuthRecordForbidden>> CheckChange(ISetting? setting, SettingScope? scope, ActionContext ctx)
    {
        var permission = PermissionToChange(setting, scope is not null);
        if (ctx.User is { } user && !user.Can(permission))
        {
            return AuthForbidden.For(permission, user);
        }

        return scope is null || await MayChangeScope(scope, ctx)
            ? new Success()
            : new AuthRecordForbidden(scope.Level.Name, scope.Id.ToString()) { SettingsOnly = true };
    }

    /// <summary>
    /// What <see cref="CheckChange"/> would answer for any setting, for a list: it asks the level about the scope once.
    /// It includes the write scope and <see cref="SettingPermissions.Change"/>, which the pipeline checks before an action
    /// runs.
    /// </summary>
    /// <param name="scope">A scope the caller may see, or null.</param>
    public async Task<Func<ISetting, SettingCanChangeDto>> CanChange(SettingScope? scope, ActionContext ctx)
    {
        var scopeOpen = scope is not null && await MayChangeScope(scope, ctx);
        return setting => new SettingCanChangeDto(
            Holds(PermissionToChange(setting, ofScope: false)),
            scope is not null && setting.Allows(scope.Level.Name) ? scopeOpen && Holds(PermissionToChange(setting, ofScope: true)) : null);

        bool Holds(string permission) => ctx.User is not { } user
            || (user.Scopes.Contains(AppScopes.Write) && user.Can(SettingPermissions.Change) && user.Can(permission));
    }

    /// <summary>
    /// The scope of a specific level when it is registered and the caller may see it; otherwise null, so a reader falls
    /// back to the standard level without learning whether the scope exists. One check, whatever is stored.
    /// </summary>
    public async Task<SettingScope?> VisibleScope(string? level, Guid? scopeId, ActionContext ctx)
        => level is { } name && scopeId is { } id && name != SettingLevel.Standard.Name
            && levels.Find(name) is { } scopes && await scopes.IsVisible(id, ctx)
            ? new SettingScope(scopes.Level, id)
            : null;

    /// <summary>
    /// The stored records of these settings, untracked, with their entries: the standard ones, and those of
    /// <paramref name="scope"/>, which the caller has already been allowed to see. Never the records of other scopes:
    /// their number grows with the records of the app.
    /// </summary>
    public static Task<List<SettingRecord>> Records(IReadOnlyCollection<string> names, SettingScope? scope, ActionContext ctx)
    {
        var standard = SettingLevel.Standard.Name;
        var level = scope?.Level.Name ?? standard;
        var scopeId = scope?.Id ?? Guid.Empty;
        return ctx.Db.SettingRecords.AsNoTracking().Include(r => r.Entries)
            .Where(r => names.Contains(r.Name) && (r.Level == standard || (r.Level == level && r.ScopeId == scopeId)))
            .ToListAsync(ctx.CancellationToken);
    }

    /// <summary>The tracked record for the setting and scope, created (and added) when none is stored yet.</summary>
    public static async Task<SettingRecord> FindOrCreate(ISetting setting, SettingScope? scope, ActionContext ctx)
    {
        var level = scope?.Level.Name ?? SettingLevel.Standard.Name;
        var scopeId = scope?.Id ?? Guid.Empty;
        if (await ctx.Db.SettingRecords.Include(r => r.Entries)
                .FirstOrDefaultAsync(r => r.Name == setting.Name && r.Level == level && r.ScopeId == scopeId, ctx.CancellationToken) is { } found)
        {
            return found;
        }

        var record = SettingRecord.Create(SettingRecordId.From(ctx.NewId()), setting.Name, level, scopeId);
        ctx.Db.Add(record);
        return record;
    }

    /// <summary>How a person names the level and scope: "the standard level", "building 3f2a…".</summary>
    public static string Describe(SettingScope? scope) => scope is null ? "the standard level" : $"{scope.Level.Name} {scope.Id}";

    private static string PermissionToChange(ISetting? setting, bool ofScope)
        => (ofScope ? setting?.ScopeChangePermission : setting?.ChangePermission) ?? SettingPermissions.Manage;

    private async Task<bool> MayChangeScope(SettingScope scope, ActionContext ctx)
        => ctx.User is null || (levels.Find(scope.Level.Name) is { } scopes && await scopes.MayChange(scope.Id, ctx));
}
