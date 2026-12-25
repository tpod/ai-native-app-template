namespace AppTemplate.Domain.Common.Settings;

/// <summary>
/// The value in force of a setting, as an action passes it to the domain. An aggregate that must keep the value it
/// started with stores these fields itself.
/// </summary>
public sealed record SettingValue<T>(
    Setting<T> Setting,
    T Value,
    string Level,
    Guid? ScopeId,
    Guid? EntryId,
    DateTimeOffset? StartsAt,
    bool IsDefault,
    bool Clamped) : ISettingValue where T : struct, IComparable<T>, IParsable<T>, IFormattable
{
    public string Name => Setting.Name;

    public string Text => Setting.Format(Value);

    public string Unit => Setting.Unit;
}
