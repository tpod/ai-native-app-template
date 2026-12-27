using AppTemplate.Api.Features.Rules;
using AppTemplate.Api.Features.Settings;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Settings;

public static class SettingsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the setting catalogue, the level scopes, the <c>Settings</c> options and the seeder of declared
    /// defaults. A misspelt time zone or two settings with one name stop the app at startup.
    /// </summary>
    public static IServiceCollection AddSettings(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddOptions<SettingsOptions>()
            .BindConfiguration(SettingsOptions.Section)
            .Validate(o => TimeZoneInfo.TryFindSystemTimeZoneById(o.TimeZone, out var zone) && zone.HasIanaId, "Settings:TimeZone must be an IANA time zone id such as Europe/Stockholm.")
            .ValidateOnStart();
        services.AddOptions<SettingCatalogOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SettingCatalogOptions>, SettingCatalogValidator>());
        services.TryAddSingleton<SettingCatalog>();
        services.TryAddSingleton<SettingLevelScopes>();
        services.TryAddSingleton<SettingLookup>();
        services.TryAddSingleton<TopicCatalog>();

        // A feature's levels and impact sentences are found by themselves, as IRecordNames are, so deleting a feature
        // folder removes them too.
        foreach (var type in typeof(Program).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            if (type.IsAssignableTo(typeof(ISettingLevelScope)))
            {
                services.TryAddEnumerable(ServiceDescriptor.Singleton(typeof(ISettingLevelScope), type));
            }

            if (type.IsAssignableTo(typeof(ISettingImpact)))
            {
                services.TryAddEnumerable(ServiceDescriptor.Scoped(typeof(ISettingImpact), type));
            }
        }

        // Stores declared defaults at startup; the check holds /health (not the live check) until they are stored.
        services.TryAddSingleton<SettingStartupReport>();
        services.TryAddSingleton<SettingSeeder>();
        services.AddHostedService(sp => sp.GetRequiredService<SettingSeeder>());
        services.AddHealthChecks().AddCheck<SettingsSeededHealthCheck>("settings_seeded");
        return services;
    }

    /// <summary>Registers the sentence a change of one setting adds to its preview's summary.</summary>
    public static IServiceCollection AddSettingImpact<TImpact>(this IServiceCollection services) where TImpact : class, ISettingImpact
    {
        services.AddScoped<ISettingImpact, TImpact>();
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
