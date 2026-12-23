namespace AppTemplate.Domain.Common.Settings;

/// <summary>
/// Where a setting's value can be set. <see cref="Standard"/> is built in and always allowed; a more specific level,
/// such as one project's own value, is declared once next to its setting, e.g. <c>new SettingLevel("project")</c>.
/// </summary>
public sealed record SettingLevel(string Name)
{
    public static SettingLevel Standard { get; } = new("standard");

    public override string ToString() => Name;
}
