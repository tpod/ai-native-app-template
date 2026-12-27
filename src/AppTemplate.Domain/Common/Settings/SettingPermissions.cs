namespace AppTemplate.Domain.Common.Settings;

/// <summary>The framework's own permissions for changing settings.</summary>
public static class SettingPermissions
{
    /// <summary>What a setting needs when it names no permission of its own. Only administrators hold it by default.</summary>
    public const string Manage = "settings.manage";

    /// <summary>To call the actions that change settings at all. It changes no value by itself.</summary>
    public const string Change = "settings.change";
}
