using AppTemplate.Api.Features.Rules;
using AppTemplate.Domain.Common.Settings;
using AppTemplate.Domain.Settings;

namespace AppTemplate.Api.Features.Settings;

/// <param name="Value">Canonical text; null for a reset.</param>
/// <param name="StartsAt">A planned start; null for "when saved", which is <paramref name="RecordedAt"/>.</param>
public sealed record SettingEntryDto(Guid EntryId, string? Value, DateTimeOffset? StartsAt, DateTimeOffset? RecordedAt, DateTimeOffset? WithdrawnAt)
{
    public static SettingEntryDto From(SettingEntry entry)
        => new(entry.Id.Value, entry.Value, entry.StartsAt, entry.RecordedAt, entry.WithdrawnAt);
}

/// <summary>A change that has not started yet.</summary>
/// <param name="SettingId">The record it belongs to: withdraw_setting_change takes it with <paramref name="EntryId"/>.</param>
/// <param name="Level">standard, or the level of the scope asked about.</param>
public sealed record PlannedChangeDto(
    Guid SettingId, string Level, Guid EntryId, string? Value, DateTimeOffset? StartsAt, DateTimeOffset? RecordedAt, DateTimeOffset? WithdrawnAt)
{
    public static PlannedChangeDto From(SettingRecord record, SettingEntry entry)
        => new(record.Id.Value, record.Level, entry.Id.Value, entry.Value, entry.StartsAt, entry.RecordedAt, entry.WithdrawnAt);
}

/// <summary>One end of a setting's range: set by a business rule, or with a short reason.</summary>
public sealed record SettingBoundDto(string Value, string? RuleId, string? RuleStatement, string? Reason);

/// <summary>The value that applies, and where it comes from.</summary>
/// <param name="ScopeId">The scope of the level that won; null for standard.</param>
/// <param name="StartsAt">When that value started; null for a declared default that is not stored yet.</param>
/// <param name="IsDefault">True when no value is stored and the declared default applies.</param>
/// <param name="Clamped">True when the stored value lies outside the range and counts as its nearest end.</param>
public sealed record SettingInForceDto(string Value, string Level, Guid? ScopeId, DateTimeOffset? StartsAt, bool IsDefault, bool Clamped)
{
    public static SettingInForceDto From(ISettingValue value) => new(
        value.Text,
        value.Level,
        value.ScopeId,
        value.StartsAt,
        value.IsDefault,
        value.Clamped);
}

/// <summary>The newest change of a setting: who made it, when, and why.</summary>
public sealed record SettingChangeDto(Guid? UserId, string? UserName, DateTimeOffset At, string? Reason);

/// <summary>A stored record of the setting: pass <paramref name="SettingId"/> to get_history or withdraw_setting_change.</summary>
public sealed record SettingRecordRefDto(Guid SettingId, string Level, Guid ScopeId);

/// <summary>Which of a setting's values the caller may change.</summary>
/// <param name="Scope">The value of the scope asked about; null without one, or when the setting has no such level.</param>
public sealed record SettingCanChangeDto(bool Standard, bool? Scope);

/// <summary>A declared setting with its value in force.</summary>
/// <param name="Type">int, decimal, duration or time.</param>
/// <param name="Default">The declared default, stored once as the first standard value.</param>
/// <param name="Levels">standard, then the more specific levels the setting allows.</param>
/// <param name="Upcoming">Planned changes of the standard level and of the scope asked about, soonest first.</param>
public sealed record SettingDto(
    string Name,
    string Label,
    string Description,
    string Type,
    string Unit,
    string Owner,
    TopicDto Topic,
    string Default,
    SettingBoundDto? Min,
    SettingBoundDto? Max,
    IReadOnlyList<string> Levels,
    SettingInForceDto InForce,
    IReadOnlyList<PlannedChangeDto> Upcoming,
    SettingChangeDto? LastChange,
    IReadOnlyList<SettingRecordRefDto> Records,
    SettingCanChangeDto CanChange);

/// <param name="InForce">The value at the moment asked about; null before the setting's first stored value.</param>
/// <param name="FirstValueAt">When the setting's first standard value started; null while none is stored.</param>
/// <param name="Entries">The entries of the record of the level asked about, in order of start.</param>
public sealed record GetSettingResult(string Name, SettingInForceDto? InForce, DateTimeOffset? FirstValueAt, IReadOnlyList<SettingEntryDto> Entries);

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
