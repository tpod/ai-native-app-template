using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Settings;

/// <summary>Finds the value of a setting in force at a moment.</summary>
public static class SettingResolver
{
    /// <summary>
    /// Tries each record from most to least specific. Within one, the entry that is not withdrawn and started last by
    /// <paramref name="at"/> wins (on a tie, the one recorded last). A value wins; a reset or no entry falls through to
    /// the next record. After the last, the declared default applies, flagged <c>IsDefault</c>. A value outside the
    /// range counts as the nearest end, flagged <c>Clamped</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">A stored value does not parse: its type changed without a new name.</exception>
    public static SettingValue<T> Resolve<T>(Setting<T> setting, IReadOnlyList<SettingRecord> mostSpecificFirst, DateTimeOffset at)
        where T : struct, IComparable<T>, IParsable<T>, IFormattable
    {
        ArgumentNullException.ThrowIfNull(setting);
        ArgumentNullException.ThrowIfNull(mostSpecificFirst);

        foreach (var record in mostSpecificFirst)
        {
            var entry = record.Entries
                .Where(e => e.WithdrawnAt is null && e.EffectiveStart is { } start && start <= at)
                .OrderByDescending(e => e.EffectiveStart)
                .ThenByDescending(e => e.RecordedAt)
                .FirstOrDefault();
            if (entry?.Value is not { } text)
            {
                continue;
            }

            if (setting.Parse(text).TryPickT1(out _, out var parsed))
            {
                throw new InvalidOperationException(
                    $"Setting {setting.Name} has a stored value '{text}' (entry {entry.Id.Value}) that is not a {setting.TypeName}. Changing a setting's type needs a new name.");
            }

            var (value, clamped) = setting.Clamp(parsed);
            return new(setting, value, record.Level, record.ScopeId == Guid.Empty ? null : record.ScopeId, entry.Id.Value, entry.EffectiveStart, false, clamped);
        }

        return new(setting, setting.Default, SettingLevel.Standard.Name, null, null, null, IsDefault: true, Clamped: false);
    }
}
