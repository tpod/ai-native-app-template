namespace AppTemplate.Domain.Common.Settings;

/// <summary>A setting's value as read for one call, without its type: for rules, history and the catalogue.</summary>
public interface ISettingValue
{
    string Name { get; }

    /// <summary>The value as canonical invariant text.</summary>
    string Text { get; }

    string Unit { get; }

    /// <summary>The level whose value won.</summary>
    string Level { get; }

    /// <summary>The scope of that level; null for standard.</summary>
    Guid? ScopeId { get; }

    /// <summary>
    /// The stored entry the value comes from: a stable id for the value used. Null only for the declared default read
    /// before it was stored (<see cref="IsDefault"/>).
    /// </summary>
    Guid? EntryId { get; }

    /// <summary>When that entry started applying; null for the declared default.</summary>
    DateTimeOffset? StartsAt { get; }

    /// <summary>True when nothing was stored yet and the declared default applies.</summary>
    bool IsDefault { get; }

    /// <summary>True when the stored value lies outside the declared range and the nearest end applies instead.</summary>
    bool Clamped { get; }
}
