using AppTemplate.Domain.Settings;

namespace AppTemplate.Api.Features.Settings;

/// <param name="Value">Canonical text; null for a reset.</param>
/// <param name="StartsAt">A planned start; null for "when saved", which is <paramref name="RecordedAt"/>.</param>
public sealed record SettingEntryDto(Guid EntryId, string? Value, DateTimeOffset? StartsAt, DateTimeOffset? RecordedAt, DateTimeOffset? WithdrawnAt)
{
    public static SettingEntryDto From(SettingEntry entry)
        => new(entry.Id.Value, entry.Value, entry.StartsAt, entry.RecordedAt, entry.WithdrawnAt);
}

/// <summary>A stored setting record: the result of the setting actions.</summary>
/// <param name="ScopeId">The scope of a specific level; null for standard.</param>
public sealed record SettingRecordDto(Guid SettingId, string Name, string Level, Guid? ScopeId, int Version, IReadOnlyList<SettingEntryDto> Entries)
{
    public static SettingRecordDto From(SettingRecord record) => new(
        record.Id.Value,
        record.Name,
        record.Level,
        record.ScopeId == Guid.Empty ? null : record.ScopeId,
        record.Version,
        [.. record.Entries.Select(SettingEntryDto.From)]);
}
