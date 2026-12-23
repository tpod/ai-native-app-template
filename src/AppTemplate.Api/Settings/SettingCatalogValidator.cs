using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Settings;

/// <summary>Refuses two settings with one name at startup, naming it.</summary>
internal sealed class SettingCatalogValidator : IValidateOptions<SettingCatalogOptions>
{
    public ValidateOptionsResult Validate(string? name, SettingCatalogOptions options)
    {
        var duplicates = options.Declared().GroupBy(s => s.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        return duplicates.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"Settings are declared twice under one name: {string.Join(", ", duplicates)}. A setting name is permanent and unique.");
    }
}
