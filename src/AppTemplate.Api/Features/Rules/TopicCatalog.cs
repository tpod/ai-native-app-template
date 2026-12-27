using AppTemplate.Api.Actions;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;

namespace AppTemplate.Api.Features.Rules;

/// <summary>Every topic that a business rule or a setting uses. Both catalogues know all of them.</summary>
/// <remarks>
/// It reads the registry on first use and not in its constructor: building the registry constructs every validator, and
/// a validator that asks for this class would then wait for the registry that is waiting for it.
/// </remarks>
public sealed class TopicCatalog(IServiceProvider services, SettingCatalog settings)
{
    private readonly Lazy<IReadOnlyList<Topic>> _all = new(() =>
    [
        .. services.GetRequiredService<ActionRegistry>().All.SelectMany(a => a.Rules).Select(r => r.Topic)
            .Concat(settings.All.Select(s => s.Topic))
            .DistinctBy(t => t.Id, StringComparer.Ordinal)
            .OrderBy(t => t.Id, StringComparer.Ordinal),
    ]);

    /// <summary>In id order.</summary>
    public IReadOnlyList<Topic> All => _all.Value;
}
