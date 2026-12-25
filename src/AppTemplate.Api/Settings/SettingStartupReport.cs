using AppTemplate.Api.Data;
using AppTemplate.Domain.Common.Settings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Settings;

/// <summary>
/// Warns about what a deploy changed under stored settings: stored names without a declaration, standard values
/// outside a narrowed range, and declared defaults that differ from the first stored value (which a changed default
/// never replaces).
/// </summary>
public sealed partial class SettingStartupReport(SettingCatalog catalog, IServiceScopeFactory scopes, TimeProvider time, ILogger<SettingStartupReport> logger)
{
    public async Task WriteAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var records = await db.SettingRecords.AsNoTracking().Include(r => r.Entries).ToListAsync(ct);
        var now = time.GetUtcNow();

        foreach (var name in records.Select(r => r.Name).Distinct().Where(n => catalog.Find(n) is null).Order(StringComparer.Ordinal))
        {
            LogUndeclared(name);
        }

        foreach (var record in records.Where(r => r.Level == SettingLevel.Standard.Name))
        {
            if (catalog.Find(record.Name) is not { } setting)
            {
                continue;
            }

            if (setting.Resolve([record], now) is { Clamped: true } value)
            {
                LogClamped(setting.Name, value.Text);
            }

            var first = record.Entries.Where(e => e.Value is not null).OrderBy(e => e.EffectiveStart).ThenBy(e => e.RecordedAt).FirstOrDefault();
            if (first?.Value is { } stored && stored != setting.DefaultText)
            {
                LogDefaultChanged(setting.Name, setting.DefaultText, stored);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Setting {Name} is stored but no longer declared; its history stays readable")]
    private partial void LogUndeclared(string name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The standard value of setting {Name} is outside its declared range and counts as {Value}")]
    private partial void LogClamped(string name, string value);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Setting {Name} declares the default {Declared}, but its first stored value is {Stored}; a declared default never replaces a stored value, use change_setting")]
    private partial void LogDefaultChanged(string name, string declared, string stored);
}
