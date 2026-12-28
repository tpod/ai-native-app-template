using AppTemplate.Api.Actions.Telemetry;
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
        services.TryAddSingleton<SchedulerMetrics>();
        services.TryAddSingleton<SchedulerProcessor>();
        services.AddHostedService<SchedulerWorker>();
        foreach (var manager in typeof(Program).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IManagesSchedule))))
        {
            services.AddSingleton(typeof(IManagesSchedule), manager);
        }

        return services;
    }
}
