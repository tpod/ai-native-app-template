using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using OneOf;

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
    /// The stored records of these settings that the caller may see, untracked, with their entries: every standard
    /// record, and a specific level's record when its scope is visible.
    /// </summary>
    public async Task<List<SettingRecord>> VisibleRecords(IReadOnlyCollection<string> names, ActionContext ctx)
    {
        var records = await ctx.Db.SettingRecords.AsNoTracking().Include(r => r.Entries)
            .Where(r => names.Contains(r.Name))
            .ToListAsync(ctx.CancellationToken);
        List<SettingRecord> visible = [];
        foreach (var record in records)
        {
            if (record.Level == SettingLevel.Standard.Name
                || (levels.Find(record.Level) is { } scopes && await scopes.IsVisible(record.ScopeId, ctx)))
            {
                visible.Add(record);
            }
        }

        return visible;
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

    /// <summary>How a person names the level and scope: "the standard level", "project 3f2a…".</summary>
    public static string Describe(SettingScope? scope) => scope is null ? "the standard level" : $"{scope.Level.Name} {scope.Id}";
}
