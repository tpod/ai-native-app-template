using AppTemplate.Domain.Common.Settings;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Settings;

/// <summary>Every declared setting, by name.</summary>
public sealed class SettingCatalog(IOptions<SettingCatalogOptions> options)
{
    private readonly Dictionary<string, ISetting> _byName = options.Value.Declared().ToDictionary(s => s.Name, StringComparer.Ordinal);

    /// <summary>In name order.</summary>
    public IReadOnlyList<ISetting> All => [.. _byName.Values.OrderBy(s => s.Name, StringComparer.Ordinal)];

    public ISetting? Find(string name) => _byName.GetValueOrDefault(name);
}
