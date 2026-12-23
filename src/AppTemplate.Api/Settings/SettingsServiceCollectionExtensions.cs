using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Settings;

public static class SettingsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the setting catalogue, the level scopes and the <c>Settings</c> options. A misspelt time zone or two
    /// settings with one name stop the app at startup.
    /// </summary>
    public static IServiceCollection AddSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<SettingsOptions>()
            .BindConfiguration(SettingsOptions.Section)
            .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out _), "Settings:TimeZone must be an IANA time zone id such as Europe/Stockholm.")
            .ValidateOnStart();
        services.AddOptions<SettingCatalogOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SettingCatalogOptions>, SettingCatalogValidator>());
        services.TryAddSingleton<SettingCatalog>();
        services.TryAddSingleton<SettingLevelScopes>();
        return services;
    }

    /// <summary>Registers the scopes of a specific setting level.</summary>
    public static IServiceCollection AddSettingLevel<TScope>(this IServiceCollection services) where TScope : class, ISettingLevelScope
    {
        services.AddSingleton<ISettingLevelScope, TScope>();
        return services;
    }

    /// <summary>Registers the scopes of a specific setting level from a factory.</summary>
    public static IServiceCollection AddSettingLevel(this IServiceCollection services, Func<IServiceProvider, ISettingLevelScope> factory)
    {
        services.AddSingleton(factory);
        return services;
    }
}
