using AppTemplate.Api.Actions.Telemetry;
using AppTemplate.Api.Data;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AppTemplate.Api.Actions.LiveUpdates;

internal static class LiveUpdateServiceCollectionExtensions
{
    public static IServiceCollection AddLiveUpdates(this IServiceCollection services)
    {
        services.AddOptions<LiveUpdateOptions>().BindConfiguration(LiveUpdateOptions.Section);
        services.TryAddScoped<ChangeFeedStore>();
        services.TryAddSingleton<LiveUpdateMetrics>();
        services.TryAddSingleton<ChangeHub>();
        services.TryAddSingleton<ChangeFeedPoller>();
        services.TryAddSingleton<ChangeStream>();
        services.AddHostedService<ChangeFeedWorker>();
        return services;
    }
}
