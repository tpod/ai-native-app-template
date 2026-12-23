using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Settings;

public readonly record struct SettingEntryId : IValueObject<SettingEntryId, Guid>
{
    private SettingEntryId(Guid value) => Value = value;

    public Guid Value { get; }

    public static SettingEntryId From(Guid value) => new(value);

    public static SettingEntryId FromTrusted(Guid value) => new(value);
}
