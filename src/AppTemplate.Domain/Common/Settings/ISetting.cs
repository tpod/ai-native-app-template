using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Settings;
using OneOf;

namespace AppTemplate.Domain.Common.Settings;

/// <summary>A setting's declaration without its type, for the catalogue and the generic actions.</summary>
public interface ISetting
{
    /// <summary>Permanent, like rule ids and event names: <c>project.open_task_limit</c>.</summary>
    string Name { get; }

    string Label { get; }

    string Description { get; }

    /// <summary>What the number counts, e.g. <c>tasks</c>; empty when it needs none.</summary>
    string Unit { get; }

    /// <summary>The role or team that decides the value.</summary>
    string Owner { get; }

    /// <summary>What the setting is about, to filter the catalogue. It never decides access.</summary>
    Topic Topic { get; }

    /// <summary>The permission to change the standard value.</summary>
    string ChangePermission { get; }

    /// <summary>
    /// The permission to change a scope's own value, such as one project's. The level then decides for which scopes. A
    /// role that gets it also needs <see cref="SettingPermissions.Change"/>.
    /// </summary>
    string ScopeChangePermission { get; }

    /// <summary><c>int</c>, <c>decimal</c>, <c>duration</c>, <c>time</c>, or the type's name.</summary>
    string TypeName { get; }

    /// <summary>The levels beside <see cref="SettingLevel.Standard"/>, which is always allowed and never listed.</summary>
    IReadOnlyList<SettingLevel> Levels { get; }

    string DefaultText { get; }

    string? MinText { get; }

    string? MaxText { get; }

    BusinessRule? MinSetBy { get; }

    BusinessRule? MaxSetBy { get; }

    string? MinReason { get; }

    string? MaxReason { get; }

    /// <summary>What a value should look like, for suggestions: "a whole number such as 10".</summary>
    string FormatHint { get; }

    /// <summary>Parses invariant text, checks the range and returns the canonical text.</summary>
    OneOf<string, ValidationError> Normalize(string raw);

    /// <summary>Whether a specific level is declared for this setting. Standard always is.</summary>
    bool Allows(string level);

    /// <summary><see cref="SettingResolver"/> without the type: the value in force at <paramref name="at"/>.</summary>
    ISettingValue Resolve(IReadOnlyList<SettingRecord> mostSpecificFirst, DateTimeOffset at);
}
