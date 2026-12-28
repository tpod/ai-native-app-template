using AppTemplate.Api.Data;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// Runs planned actions in the background when they are due, waits <see cref="SchedulerOptions.PollInterval"/> when
/// nothing is, and deletes old finished runs at most once an hour. Idle when <see cref="SchedulerOptions.WorkerEnabled"/>
/// is false (tests run due actions themselves).
/// </summary>
internal sealed partial class SchedulerWorker(
    SchedulerProcessor processor,
    IServiceScopeFactory scopes,
    TimeProvider time,
    IOptions<SchedulerOptions> options,
    ILogger<SchedulerWorker> logger) : BackgroundService
{
    private static readonly TimeSpan RetentionInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan CountInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (!o.WorkerEnabled)
        {
            return;
        }

        var nextRetention = time.GetUtcNow();
        var nextCount = nextRetention;
        var reported = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!reported)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<ScheduleStartupReport>().LogAsync(stoppingToken);
                    reported = true;
                }

                var claimed = await processor.RunOnceAsync(stoppingToken);
                if (time.GetUtcNow() >= nextRetention)
                {
                    await DeleteOldAsync(o, stoppingToken);
                    nextRetention = time.GetUtcNow() + RetentionInterval;
                }

                if (time.GetUtcNow() >= nextCount)
                {
                    await processor.CountWaitingAsync(stoppingToken);
                    nextCount = time.GetUtcNow() + CountInterval;
                }

                if (claimed == 0)
                {
                    await Task.Delay(o.PollInterval, time, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // The worker is a top-level loop: log and keep running.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogLoopFailed(ex);
                await Task.Delay(o.PollInterval, time, stoppingToken);
            }
        }
    }

    private async Task DeleteOldAsync(SchedulerOptions o, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScheduledRunStore>();
        await store.DeleteFinishedBeforeAsync(time.GetUtcNow().AddDays(-o.RetentionDays), ct);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Scheduler worker loop failed; retrying after the poll interval")]
    private partial void LogLoopFailed(Exception exception);
}
