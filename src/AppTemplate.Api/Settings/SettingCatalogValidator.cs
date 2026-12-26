using AppTemplate.Api.Data;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Settings;

/// <summary>Refuses, at startup and naming them, two settings with one name and a unit too long to store with a change.</summary>
internal sealed class SettingCatalogValidator : IValidateOptions<SettingCatalogOptions>
{
    public ValidateOptionsResult Validate(string? name, SettingCatalogOptions options)
    {
        var declared = options.Declared().ToList();
        var duplicates = declared.GroupBy(s => s.Name, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
        {
            return ValidateOptionsResult.Fail($"Settings are declared twice under one name: {string.Join(", ", duplicates)}. A setting name is permanent and unique.");
        }

        var longUnits = declared.Where(s => s.Unit.Length > SettingUseConfiguration.UnitMaxLength).Select(s => s.Name).ToList();
        return longUnits.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail($"Settings declare a unit longer than {SettingUseConfiguration.UnitMaxLength} characters: {string.Join(", ", longUnits)}. Shorten the unit.");
    }
}
