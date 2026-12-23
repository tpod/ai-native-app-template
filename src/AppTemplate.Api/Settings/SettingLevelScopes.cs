namespace AppTemplate.Api.Settings;

/// <summary>The registered <see cref="ISettingLevelScope"/>s, by level name.</summary>
public sealed class SettingLevelScopes(IEnumerable<ISettingLevelScope> scopes)
{
    private readonly Dictionary<string, ISettingLevelScope> _byLevel = scopes.ToDictionary(s => s.Level.Name, StringComparer.Ordinal);

    public ISettingLevelScope? Find(string level) => _byLevel.GetValueOrDefault(level);
}
