using AppTemplate.Domain.Common;
using OneOf;
using OneOf.Types;

namespace AppTemplate.Domain.Settings;

/// <summary>
/// The stored values of one setting at one level and scope, e.g. <c>work_order.cost_limit</c> for one building. Its
/// <see cref="AggregateRoot{TId}.Version"/> and history are per value, so changing one setting never makes a preview
/// of another stale.
/// </summary>
/// <remarks>
/// Not <see cref="IAccessGrouped"/>: a standard value is for everyone with <c>settings.read</c>, and the groups of a
/// specific level belong to its scope (a building), which the Api checks through the level.
/// </remarks>
[ReadPermission("settings.read")]
public sealed class SettingRecord : AggregateRoot<SettingRecordId>
{
    private readonly List<SettingEntry> _entries = [];

    // EF only.
    private SettingRecord()
    {
        Name = null!;
        Level = null!;
    }

    private SettingRecord(SettingRecordId id, string name, string level, Guid scopeId)
    {
        Id = id;
        Name = name;
        Level = level;
        ScopeId = scopeId;
    }

    public string Name { get; private set; }

    public string Level { get; private set; }

    /// <summary>The scope of a specific level, e.g. a building id; <see cref="Guid.Empty"/> for standard.</summary>
    public Guid ScopeId { get; private set; }

    public IReadOnlyList<SettingEntry> Entries => _entries;

    /// <summary>A record without entries. Its first entry raises the event that covers the creation.</summary>
    public static SettingRecord Create(SettingRecordId id, string name, string level, Guid scopeId)
        => new(id, name, level, scopeId);

    /// <param name="valueText">Canonical text, already checked against the setting's range; null resets a specific level.</param>
    /// <param name="startsAt">A planned start; null means when the change commits.</param>
    public OneOf<Success, SettingStartsInPast> Schedule(SettingEntryId entryId, string? valueText, DateTimeOffset? startsAt, DateTimeOffset now)
    {
        if (startsAt is { } start && start <= now)
        {
            return new SettingStartsInPast(start, now);
        }

        _entries.Add(new SettingEntry(entryId, valueText, startsAt));
        Raise(valueText is null
            ? new SettingValueReset(Id.Value, Name, Level, ScopeId, entryId.Value, startsAt)
            : new SettingValueScheduled(Id.Value, Name, Level, ScopeId, entryId.Value, valueText, startsAt));
        return new Success();
    }

    /// <summary>Withdraws a planned entry before it starts. Withdrawing one that is already withdrawn changes nothing.</summary>
    public OneOf<Success, SettingEntryNotFound, SettingEntryStarted> Withdraw(SettingEntryId entryId, DateTimeOffset now)
    {
        if (_entries.Find(e => e.Id == entryId) is not { } entry)
        {
            return new SettingEntryNotFound(Id, entryId);
        }

        if (entry.WithdrawnAt is not null)
        {
            return new Success();
        }

        // A "now" entry starts when it commits, so it has always started by the time anyone can name it.
        if (entry.EffectiveStart is not { } start || start <= now)
        {
            return new SettingEntryStarted(Id, entryId, entry.EffectiveStart ?? now);
        }

        entry.Withdraw(now);
        Raise(new SettingChangeWithdrawn(Id.Value, Name, entryId.Value));
        return new Success();
    }

    /// <summary>Stores the declared default as the first standard value, starting when it commits.</summary>
    public OneOf<Success> Seed(SettingEntryId entryId, string valueText)
    {
        _entries.Add(new SettingEntry(entryId, valueText, null));
        Raise(new SettingSeeded(Id.Value, Name, entryId.Value, valueText));
        return new Success();
    }

    /// <summary>Entries that are not withdrawn and are planned to start after <paramref name="start"/>.</summary>
    public IReadOnlyList<SettingEntry> PlannedAfter(DateTimeOffset start)
        => [.. _entries.Where(e => e.WithdrawnAt is null && e.StartsAt is { } s && s > start).OrderBy(e => e.StartsAt)];
}
