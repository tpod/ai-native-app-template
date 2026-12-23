using AppTemplate.Domain.Common;

namespace AppTemplate.Domain.Settings;

public readonly record struct SettingRecordId : IValueObject<SettingRecordId, Guid>
{
    private SettingRecordId(Guid value) => Value = value;

    public Guid Value { get; }

    public static SettingRecordId From(Guid value) => new(value);

    public static SettingRecordId FromTrusted(Guid value) => new(value);
}
