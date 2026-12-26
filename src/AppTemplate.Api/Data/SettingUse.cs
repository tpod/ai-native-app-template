using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Data;

/// <summary>
/// One setting value that a committed execute read, stored append-only in the same transaction as the change. The
/// <see cref="HistoryEntry"/> rows with the same <see cref="ExecutionId"/> are the change. Settings history says what a
/// value was at a moment; this says which values a change actually used, at which scope, and whether one was clamped.
/// </summary>
public sealed class SettingUse
{
    // EF only.
    private SettingUse()
    {
        Name = null!;
        Value = null!;
        Unit = null!;
        Level = null!;
    }

    public SettingUse(Guid executionId, ISettingValue value, DateTimeOffset occurredAt)
    {
        ArgumentNullException.ThrowIfNull(value);
        ExecutionId = executionId;
        Name = value.Name;
        Value = value.Text;
        Unit = value.Unit;
        Level = value.Level;
        ScopeId = value.ScopeId;
        EntryId = value.EntryId;
        StartsAt = value.StartsAt;
        IsDefault = value.IsDefault;
        Clamped = value.Clamped;
        OccurredAt = occurredAt;
    }

    public long Id { get; init; }

    public Guid ExecutionId { get; init; }

    public string Name { get; init; }

    /// <summary>The value as canonical invariant text.</summary>
    public string Value { get; init; }

    public string Unit { get; init; }

    /// <summary>The level whose value won.</summary>
    public string Level { get; init; }

    /// <summary>The scope of that level; null for standard.</summary>
    public Guid? ScopeId { get; init; }

    /// <summary>The stored entry the value came from; null only for a declared default read before it was stored.</summary>
    public Guid? EntryId { get; init; }

    /// <summary>When that entry started applying; null for the declared default.</summary>
    public DateTimeOffset? StartsAt { get; init; }

    public bool IsDefault { get; init; }

    /// <summary>True when the stored value lay outside the range and the nearest end applied instead.</summary>
    public bool Clamped { get; init; }

    public DateTimeOffset OccurredAt { get; init; }
}
