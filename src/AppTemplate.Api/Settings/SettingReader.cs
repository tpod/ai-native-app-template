using AppTemplate.Api.Actions;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Settings;

/// <summary>
/// Reads the value of a setting in force, as <c>ctx.Settings</c>. Reads are untracked, so a setting read never joins
/// the preview's aggregate versions, and each value read is recorded in <c>ctx.SettingsUsed</c>.
/// </summary>
public sealed class SettingReader
{
    private readonly ActionContext _ctx;
    private readonly Dictionary<(string Name, SettingScope? Scope, DateTimeOffset? At), ISettingValue> _read = [];

    internal SettingReader(ActionContext ctx) => _ctx = ctx;

    /// <summary>
    /// The value in force: the scope's own value when it has one, otherwise the standard value, otherwise the declared
    /// default (<c>IsDefault</c>, until the startup seed has stored it).
    /// </summary>
    /// <param name="scope">A specific level's scope, such as one building; null reads the standard value.</param>
    /// <param name="at">The moment to ask about; null means now.</param>
    public async Task<SettingValue<T>> Get<T>(Setting<T> setting, SettingScope? scope = null, DateTimeOffset? at = null)
        where T : struct, IComparable<T>, IParsable<T>, IFormattable
    {
        ArgumentNullException.ThrowIfNull(setting);
        var key = (setting.Name, scope, at);
        if (_read.TryGetValue(key, out var known))
        {
            return (SettingValue<T>)known;
        }

        var records = await Load(setting.Name, scope);
        var value = SettingResolver.Resolve(setting, records, at ?? _ctx.Time.GetUtcNow());
        _read[key] = value;
        _ctx.AddSettingUsed(value);
        return value;
    }

    /// <summary><see cref="Get{T}"/> for a setting whose type the caller does not know, such as the generic setting actions.</summary>
    public async Task<ISettingValue> GetAny(ISetting setting, SettingScope? scope = null, DateTimeOffset? at = null)
    {
        ArgumentNullException.ThrowIfNull(setting);
        var key = (setting.Name, scope, at);
        if (_read.TryGetValue(key, out var known))
        {
            return known;
        }

        var value = setting.Resolve(await Load(setting.Name, scope), at ?? _ctx.Time.GetUtcNow());
        _read[key] = value;
        _ctx.AddSettingUsed(value);
        return value;
    }

    /// <summary>The records for the scope (if any) and standard, most specific first.</summary>
    internal async Task<IReadOnlyList<SettingRecord>> Load(string name, SettingScope? scope)
    {
        var standard = SettingLevel.Standard.Name;
        var level = scope?.Level.Name;
        var scopeId = scope?.Id ?? Guid.Empty;
        var records = await _ctx.Db.SettingRecords.AsNoTracking()
            .Include(r => r.Entries)
            .Where(r => r.Name == name && ((r.Level == standard && r.ScopeId == Guid.Empty) || (r.Level == level && r.ScopeId == scopeId)))
            .ToListAsync(_ctx.CancellationToken);
        return [.. records.OrderBy(r => r.Level == standard ? 1 : 0)];
    }
}
