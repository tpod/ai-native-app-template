using System.Globalization;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Settings;
using OneOf;

namespace AppTemplate.Domain.Common.Settings;

/// <summary>
/// A business value that people and agents change while the app runs, declared once as a <c>static readonly</c> field in
/// <c>&lt;Aggregate&gt;Settings.cs</c>. The value in force comes from the database; <see cref="Default"/> is only the
/// first value stored for a new setting.
/// </summary>
/// <remarks>
/// Values are stored and sent as invariant text: <c>10</c>, <c>7.5</c>, <c>3.00:00:00</c> (a duration, format <c>c</c>)
/// and <c>17:00</c>. Changing the type means a new name.
/// </remarks>
public sealed class Setting<T> : ISetting where T : struct, IComparable<T>, IParsable<T>, IFormattable
{
    private const string TimeWithSeconds = "HH:mm:ss.FFFFFFF";

    public required string Name { get; init; }

    public required string Label { get; init; }

    public required string Description { get; init; }

    public required string Unit { get; init; }

    public required string Owner { get; init; }

    /// <inheritdoc/>
    public required Topic Topic { get; init; }

    /// <inheritdoc/>
    public string ChangePermission { get; init; } = SettingPermissions.Manage;

    /// <inheritdoc/>
    public string ScopeChangePermission { get; init; } = SettingPermissions.Manage;

    /// <summary>The first value stored when the setting is new. Changing it later changes nothing already stored.</summary>
    public required T Default { get; init; }

    public SettingBound<T>? Min { get; init; }

    public SettingBound<T>? Max { get; init; }

    /// <inheritdoc/>
    public IReadOnlyList<SettingLevel> Levels { get; init; } = [];

    public string TypeName => typeof(T) switch
    {
        var t when t == typeof(int) => "int",
        var t when t == typeof(decimal) => "decimal",
        var t when t == typeof(TimeSpan) => "duration",
        var t when t == typeof(TimeOnly) => "time",
        var t => t.Name,
    };

    public string DefaultText => Format(Default);

    public string? MinText => Min is { } min ? Format(min.Value) : null;

    public string? MaxText => Max is { } max ? Format(max.Value) : null;

    public BusinessRule? MinSetBy => Min?.SetBy;

    public BusinessRule? MaxSetBy => Max?.SetBy;

    public string? MinReason => Min?.Reason;

    public string? MaxReason => Max?.Reason;

    public string FormatHint => typeof(T) switch
    {
        var t when t == typeof(int) => "a whole number such as 10",
        var t when t == typeof(decimal) => "a number with a point, such as 7.5",
        var t when t == typeof(TimeSpan) => "a duration as days.hours:minutes:seconds, such as 3.00:00:00",
        var t when t == typeof(TimeOnly) => "a time as hours:minutes, such as 17:00",
        _ => $"a {TypeName} written the invariant way, such as {DefaultText}",
    };

    public bool Allows(string level)
        => level == SettingLevel.Standard.Name || Levels.Any(l => l.Name == level);

    public ISettingValue Resolve(IReadOnlyList<SettingRecord> mostSpecificFirst, DateTimeOffset at)
        => SettingResolver.Resolve(this, mostSpecificFirst, at);

    /// <summary>The canonical invariant text of a value.</summary>
    public string Format(T value) => value switch
    {
        TimeSpan span => span.ToString("c", CultureInfo.InvariantCulture),
        // Seconds only when there are any, so "17:00" stays the common form and no precision is lost.
        TimeOnly time => time.ToString(time.Ticks % TimeSpan.TicksPerMinute == 0 ? "HH:mm" : TimeWithSeconds, CultureInfo.InvariantCulture),
        _ => value.ToString(null, CultureInfo.InvariantCulture),
    };

    /// <summary>Parses invariant text exactly: no spaces, no thousands separators, no exponent, no unit.</summary>
    public OneOf<T, ValidationError> Parse(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        return TryParse(raw, out var value)
            ? value
            : new ValidationError("setting.value_invalid", $"'{raw}' is not a valid value for {Name}.", $"Write {FormatHint}.");
    }

    public bool InRange(T value)
        => (Min is not { } min || value.CompareTo(min.Value) >= 0) && (Max is not { } max || value.CompareTo(max.Value) <= 0);

    /// <summary>The nearest end of the range for a value outside it.</summary>
    public (T Value, bool Clamped) Clamp(T value)
        => Min is { } min && value.CompareTo(min.Value) < 0 ? (min.Value, true)
            : Max is { } max && value.CompareTo(max.Value) > 0 ? (max.Value, true)
            : (value, false);

    public OneOf<string, ValidationError> Normalize(string raw)
    {
        var parsed = Parse(raw);
        if (parsed.TryPickT1(out var invalid, out var value))
        {
            return invalid;
        }

        return InRange(value)
            ? Format(value)
            : new ValidationError("setting.out_of_range", $"{Name} must be {RangeText()}.", $"Choose a value {RangeText()}.");
    }

    private string RangeText() => (MinText, MaxText) switch
    {
        ({ } min, { } max) => $"from {min} to {max}{UnitSuffix}",
        ({ } min, null) => $"of at least {min}{UnitSuffix}",
        (null, { } max) => $"of at most {max}{UnitSuffix}",
        _ => "of any size",
    };

    private string UnitSuffix => Unit.Length == 0 ? "" : $" {Unit}";

    private static bool TryParse(string raw, out T value)
    {
        var culture = CultureInfo.InvariantCulture;
        bool ok;
        object? parsed;
        switch (default(T))
        {
            case int:
                ok = int.TryParse(raw, NumberStyles.AllowLeadingSign, culture, out var i);
                parsed = i;
                break;
            case decimal:
                ok = decimal.TryParse(raw, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, culture, out var d);
                parsed = d;
                break;
            case TimeSpan:
                ok = TimeSpan.TryParseExact(raw, "c", culture, out var s);
                parsed = s;
                break;
            case TimeOnly:
                ok = TimeOnly.TryParseExact(raw, ["HH:mm", TimeWithSeconds], culture, DateTimeStyles.None, out var t);
                parsed = t;
                break;
            default:
                ok = raw.Length > 0 && raw.Trim().Length == raw.Length && T.TryParse(raw, culture, out var other);
                parsed = ok ? T.Parse(raw, culture) : null;
                break;
        }

        value = ok ? (T)parsed! : default;
        return ok;
    }
}
