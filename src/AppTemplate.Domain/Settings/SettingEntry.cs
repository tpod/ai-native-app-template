using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Settings;

/// <summary>
/// One dated value of a setting record. Only start moments are stored, never periods, so entries cannot overlap: the
/// latest start that has arrived wins.
/// </summary>
public sealed class SettingEntry : Entity<SettingEntryId>, ICommitStamped
{
    // EF only.
    private SettingEntry()
    {
    }

    internal SettingEntry(SettingEntryId id, string? value, DateTimeOffset? startsAt)
    {
        Id = id;
        Value = value;
        StartsAt = startsAt;
    }

    /// <summary>Canonical invariant text; null means "follow the less specific level" from this entry's start.</summary>
    public string? Value { get; private set; }

    /// <summary>A planned start (midnight of a day in the app's zone); null means "when saved".</summary>
    public DateTimeOffset? StartsAt { get; private set; }

    public DateTimeOffset? RecordedAt { get; private set; }

    /// <summary>Set when a planned entry is withdrawn before it starts. A withdrawn entry never applies.</summary>
    [WhenSaved]
    public DateTimeOffset? WithdrawnAt { get; private set; }

    /// <summary>When the entry applies from; null until a "now" entry has committed.</summary>
    public DateTimeOffset? EffectiveStart => StartsAt ?? RecordedAt;

    public void StampCommit(DateTimeOffset at) => RecordedAt ??= at;

    internal void Withdraw(DateTimeOffset at) => WithdrawnAt = at;
}
