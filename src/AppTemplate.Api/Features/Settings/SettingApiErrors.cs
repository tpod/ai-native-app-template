using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Api.Features.Settings;

[Error("setting.not_found", ErrorKind.NotFound, "Setting not found")]
public sealed record SettingNotFound(string Name) : AppError
{
    public override string Message => $"There is no setting '{Name}'.";
    public override string Suggestion => "list_settings shows every setting with its name.";
    public override object? Details => new { name = Name };
}

/// <summary>No stored setting record with this id that the caller may see. A record of a hidden scope answers the same.</summary>
[Error("setting.record_not_found", ErrorKind.NotFound, "Setting record not found")]
public sealed record SettingRecordNotFound(Guid SettingId) : AppError
{
    public override string Message => $"There is no stored setting {SettingId} that you can see.";
    public override string Suggestion => "get_setting and list_settings show each stored setting with its settingId.";
    public override object? Details => new { settingId = SettingId };
}

[Error("setting.level_not_allowed", ErrorKind.Validation, "Level not allowed for this setting")]
public sealed record SettingLevelNotAllowed(string Name, string Level, IReadOnlyList<string> Allowed) : AppError
{
    public override string Message => $"Setting '{Name}' cannot be set at the level '{Level}'.";
    public override string Suggestion => $"Use one of these levels: {string.Join(", ", Allowed)}.";
    public override object? Details => new { name = Name, level = Level, allowed = Allowed };
}

[Error("setting.scope_not_found", ErrorKind.NotFound, "Setting scope not found")]
public sealed record SettingScopeNotFound(string Level, Guid ScopeId) : AppError
{
    public override string Message => $"There is no {Level} {ScopeId} that you can see.";
    public override string Suggestion => $"Check the {Level} id; the {Level}'s own list shows the ids you can use.";
    public override object? Details => new { level = Level, scopeId = ScopeId };
}

[Error("setting.out_of_range", ErrorKind.Validation, "Setting value out of range")]
public sealed record SettingOutOfRange(ISetting Setting, string Value) : AppError
{
    public override string Message => $"{Value} is outside the range of '{Setting.Name}'.";

    public override string Suggestion => (Setting.MinText, Setting.MaxText) switch
    {
        ({ } min, { } max) => $"Choose a value from {min} to {max}{UnitSuffix}.",
        ({ } min, null) => $"Choose a value of at least {min}{UnitSuffix}.",
        (null, { } max) => $"Choose a value of at most {max}{UnitSuffix}.",
        _ => "Choose another value.",
    };

    public override object? Details => new
    {
        name = Setting.Name,
        value = Value,
        min = Setting.MinText,
        max = Setting.MaxText,
        minSetBy = Setting.MinSetBy is { } minRule ? new { id = minRule.Id, statement = minRule.Statement } : null,
        maxSetBy = Setting.MaxSetBy is { } maxRule ? new { id = maxRule.Id, statement = maxRule.Statement } : null,
        minReason = Setting.MinReason,
        maxReason = Setting.MaxReason,
    };

    private string UnitSuffix => Setting.Unit.Length == 0 ? "" : $" {Setting.Unit}";
}
