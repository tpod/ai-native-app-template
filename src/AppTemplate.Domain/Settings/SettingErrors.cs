using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Settings;

[Error("setting.starts_in_past", ErrorKind.Validation, "Setting change starts in the past")]
public sealed record SettingStartsInPast(DateTimeOffset StartsAt, DateTimeOffset Now) : AppError
{
    public override string Message => $"A change cannot start at {StartsAt:yyyy-MM-dd HH:mm} UTC: that moment has passed.";
    public override string Suggestion => "Leave startsOn empty to start now, or choose a later day.";
    public override object? Details => new { startsAt = StartsAt, now = Now };
}

[Error("setting.entry_not_found", ErrorKind.NotFound, "Setting change not found")]
public sealed record SettingEntryNotFound(SettingRecordId SettingId, SettingEntryId EntryId) : AppError
{
    public override string Message => $"Setting {SettingId.Value} has no change {EntryId.Value}.";
    public override string Suggestion => "get_setting lists the setting's changes with their ids.";
    public override object? Details => new { settingId = SettingId.Value, entryId = EntryId.Value };
}

[Error("setting.entry_started", ErrorKind.Conflict, "Setting change already started")]
public sealed record SettingEntryStarted(SettingRecordId SettingId, SettingEntryId EntryId, DateTimeOffset StartedAt) : AppError
{
    public override string Message => $"Change {EntryId.Value} applies since {StartedAt:yyyy-MM-dd HH:mm} UTC and can no longer be withdrawn.";
    public override string Suggestion => "Schedule a new value with change_setting instead.";
    public override object? Details => new { settingId = SettingId.Value, entryId = EntryId.Value, startedAt = StartedAt };
}
