using AppTemplate.Api.Actions.Telemetry;
using AppTemplate.Api.Data;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>
/// Reads the changes committed by any instance and hands them to this instance's streams. Not an outbox subscriber: the
/// outbox gives each event to one instance, and here every instance needs every change.
/// </summary>
public sealed class ChangeFeedPoller(
    IServiceScopeFactory scopes, ChangeHub hub, TimeProvider time, IOptions<LiveUpdateOptions> options, LiveUpdateMetrics metrics)
{
    private const int StartupIds = 1000;

    private readonly ChangeFeedCursor _cursor = new(options.Value.LateCommitWindow);
    private bool _started;

    /// <summary>One turn. Not for concurrent use.</summary>
    public async Task PollOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ChangeFeedStore>();
        if (!_started)
        {
            _cursor.Start(await store.ReadLatestIdsAsync(StartupIds, ct), time.GetUtcNow());
            _started = true;

            // The rows just counted as seen never reach AffectedBy, so a role or membership change among them would
            // leave a stream that opened earlier with access its user no longer has. A changed access sends Clear.
            foreach (var subscription in hub.All)
            {
                await subscription.RefreshAccessAsync(ct);
            }

            // These rows count as seen, but a browser that connected before this poll may have missed some of them.
            hub.ResetAll(LiveUpdateMetrics.Startup);
        }

        var rows = await store.ReadAfterAsync(_cursor.SafeId, limit: null, ct);
        var now = time.GetUtcNow();
        var fresh = _cursor.Accept(rows, now);
        foreach (var row in fresh)
        {
            metrics.Lag(now - row.OccurredAt);
        }

        // Access first: a user who just lost a role must not get the hints that come with it.
        foreach (var subscription in hub.AffectedBy(fresh))
        {
            await subscription.RefreshAccessAsync(ct);
        }

        hub.Publish(fresh, _cursor.SafeId);
    }
}
