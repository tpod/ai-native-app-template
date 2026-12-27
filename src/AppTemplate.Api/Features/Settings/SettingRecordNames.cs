using AppTemplate.Api.Data;
using AppTemplate.Api.Features.History;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.Settings;

/// <summary>Names a setting record by its setting's label, and for a specific level also by its scope: "Cost limit (building 3f2a…)".</summary>
public sealed class SettingRecordNames(SettingCatalog catalog) : IRecordNames
{
    public string AggregateType => nameof(SettingRecord);

    public async Task<IReadOnlyDictionary<Guid, string>> FindAsync(AppDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        List<SettingRecordId> wanted = [.. ids.Select(SettingRecordId.From)];
        var records = await db.SettingRecords.AsNoTracking()
            .Where(r => wanted.Contains(r.Id))
            .Select(r => new { r.Id, r.Name, r.Level, r.ScopeId })
            .ToListAsync(ct);
        return records.ToDictionary(
            r => r.Id.Value,
            r =>
            {
                var label = catalog.Find(r.Name)?.Label ?? r.Name;
                return r.Level == SettingLevel.Standard.Name ? label : $"{label} ({r.Level} {r.ScopeId})";
            });
    }
}
