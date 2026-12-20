using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>Polls the change feed on every instance. Idle when <see cref="LiveUpdateOptions.WorkerEnabled"/> is false.</summary>
internal sealed partial class ChangeFeedWorker(
    ChangeFeedPoller poller, TimeProvider time, IOptions<LiveUpdateOptions> options, ILogger<ChangeFeedWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (!o.WorkerEnabled)
        {
            return;
        }

        var failing = false;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await poller.PollOnceAsync(stoppingToken);
                failing = false;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // The worker is a top-level loop: log and keep polling from the same position.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // Once per outage: at two polls a second, every further line would say the same.
                if (!failing)
                {
                    LogPollFailed(ex);
                }

                failing = true;
            }

            await Task.Delay(o.PollInterval, time, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading changes for live updates failed; retrying at every poll")]
    private partial void LogPollFailed(Exception exception);
}
