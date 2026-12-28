using AppTemplate.Api.Data;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AppTemplate.Api.Actions.Scheduling;

internal static class SchedulerServiceCollectionExtensions
{
    /// <summary>The catalogue of what can be planned, and the worker that runs planned actions when they are due.</summary>
    public static IServiceCollection AddScheduler(this IServiceCollection services)
    {
        services.AddOptions<SchedulerOptions>().BindConfiguration(SchedulerOptions.Section);
        services.TryAddSingleton<ScheduleCatalog>();
        services.TryAddScoped<ScheduledRunStore>();
        services.TryAddScoped<ScheduleStartupReport>();
        services.TryAddSingleton<SchedulerProcessor>();
        services.AddHostedService<SchedulerWorker>();
        return services;
    }
}
