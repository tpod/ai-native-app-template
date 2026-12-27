using AppTemplate.Domain.Common.Settings;

namespace AppTemplate.Domain.Buildings;

public static class BuildingSettings
{
    /// <summary>A value for one building, which wins over the standard value.</summary>
    public static readonly SettingLevel Level = new("building");

    /// <summary>To change a building's own values. Only its officers may, whoever holds this: see the level's scopes in the Api.</summary>
    public const string ChangePermission = "buildings.settings";
}
