using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Settings;

// None is an IWebhookEvent: settings are internal business values, and a receiver may not be meant to see them.

/// <summary>A new value for a setting at one level and scope; <c>StartsAt</c> null means "when saved".</summary>
[Event("setting.value_scheduled", 1)]
public sealed record SettingValueScheduled(Guid RecordId, string Name, string Level, Guid ScopeId, Guid EntryId, string Value, DateTimeOffset? StartsAt) : IDomainEvent;

/// <summary>A specific level follows the less specific one again from <c>StartsAt</c> (null: when saved).</summary>
[Event("setting.value_reset", 1)]
public sealed record SettingValueReset(Guid RecordId, string Name, string Level, Guid ScopeId, Guid EntryId, DateTimeOffset? StartsAt) : IDomainEvent;

[Event("setting.change_withdrawn", 1)]
public sealed record SettingChangeWithdrawn(Guid RecordId, string Name, Guid EntryId) : IDomainEvent;

/// <summary>The declared default stored as the first standard value.</summary>
[Event("setting.seeded", 1)]
public sealed record SettingSeeded(Guid RecordId, string Name, Guid EntryId, string Value) : IDomainEvent;
