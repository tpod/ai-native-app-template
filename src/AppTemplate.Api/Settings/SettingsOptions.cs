namespace AppTemplate.Api.Settings;

/// <summary>Section <c>Settings</c>: how runtime settings behave in this app.</summary>
public sealed class SettingsOptions
{
    public const string Section = "Settings";

    /// <summary>
    /// The IANA time zone whose calendar days a change's <c>startsOn</c> means, e.g. <c>Europe/Stockholm</c>. Set it once:
    /// changing it moves no stored start, but changes which day "today" is.
    /// </summary>
    public string TimeZone { get; set; } = "UTC";

    /// <summary>Store each declared setting's default at startup when it has no stored value yet.</summary>
    public bool SeedOnStartup { get; set; } = true;

    /// <summary>The zone named by <see cref="TimeZone"/>; validated at startup.</summary>
    public TimeZoneInfo Zone => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
}
