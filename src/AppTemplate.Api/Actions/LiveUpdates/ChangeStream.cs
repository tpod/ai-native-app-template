using System.Globalization;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AppTemplate.Api.Actions.Telemetry;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>The events of one open stream: hello, what was missed since the last connection, then live changes.</summary>
internal sealed class ChangeStream(
    ChangeHub hub,
    IServiceScopeFactory scopes,
    TimeProvider time,
    IHostApplicationLifetime host,
    IOptions<LiveUpdateOptions> options,
    LiveUpdateMetrics metrics)
{
    private const double LifetimeSpread = 0.2;

    /// <param name="types">Aggregate type names as in the model, or null for every type the user may read.</param>
    /// <param name="resumeFrom">The position the browser arrived with, unchecked. Null on its first connection.</param>
    public async IAsyncEnumerable<SseItem<string>> ReadAsync(
        CallerIdentity identity, IReadOnlySet<string>? types, string? resumeFrom, [EnumeratorCancellation] CancellationToken ct)
    {
        using var lifetime = new CancellationTokenSource(Lifetime(), time);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(ct, host.ApplicationStopping, lifetime.Token);

        // Subscribed before anything is read, so a change is in the replay, in the live batches, or in both.
        var start = hub.Position;
        using var subscription = hub.Subscribe(identity, types);
        if (!await OrEnd(subscription.RefreshAccessAsync(end.Token), end.Token))
        {
            yield break;
        }

        // Until the replay is sent in full, a lost connection must resume from where the browser was. An unreadable
        // position is not repeated: without an id, the browser keeps its own and gets the reset next time.
        var position = Parse(resumeFrom);
        yield return Event("hello", new { userId = identity.UserId.Value }, resumeFrom is null ? start : position);

        if (resumeFrom is not null)
        {
            var missed = position is { } from
                ? await OrEnd(ReplayAsync(subscription, from, end.Token), end.Token)
                : new Replay(LiveUpdateMetrics.Position, []);
            if (missed is null)
            {
                yield break;
            }

            if (missed.ResetReason is { } reason)
            {
                metrics.ResetSent(reason);
                yield return Event("reset", new { clear = true }, start);
            }
            else
            {
                metrics.Replayed();
                if (missed.Changes.Count > 0)
                {
                    metrics.HintsSent(missed.Changes.Count);
                    yield return Event("changes", new { changes = missed.Changes }, position);
                }
            }
        }

        while (await OrEnd(subscription.ReadAsync(options.Value.HeartbeatInterval, end.Token).AsTask(), end.Token) is { } batch)
        {
            yield return batch switch
            {
                { Reset: not ResetKind.None } => Event("reset", new { clear = batch.Reset == ResetKind.Clear }, batch.Position),
                { Changes.Count: > 0 } => Event("changes", new { changes = batch.Changes }, batch.Position),
                _ => Event("ping", new { }, batch.Position),
            };
        }
    }

    private async Task<Replay?> ReplayAsync(ChangeSubscription subscription, long after, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ChangeFeedStore>();
        var newest = await store.ReadLatestIdsAsync(1, ct);
        var max = options.Value.MaxReplayRows;
        var rows = await store.ReadAfterAsync(after, max + 1, ct);

        // A position past the newest row comes from another database, for example before a restore.
        if (after > (newest.Count == 0 ? 0 : newest[0]) || rows.Count > max)
        {
            return new Replay(LiveUpdateMetrics.Position, []);
        }

        if (rows.Any(row => hub.MayChangeAccess(row, subscription.Identity)))
        {
            return new Replay(LiveUpdateMetrics.AccessChanged, []);
        }

        return new Replay(null, [.. rows
            .Where(subscription.CanSee)
            .GroupBy(r => (r.AggregateType, r.AggregateId))
            .Select(g => new ChangeHint(g.Key.AggregateType, g.Key.AggregateId, g.Max(r => r.AggregateVersion)))]);
    }

    /// <summary>The answer, or the default when the stream ended while waiting. That is a normal end, not an error.</summary>
    private static async Task<T?> OrEnd<T>(Task<T> work, CancellationToken end)
    {
        try
        {
            return await work;
        }
        catch (OperationCanceledException) when (end.IsCancellationRequested)
        {
            return default;
        }
    }

    /// <summary>Varied, so the browsers that connected together after a deploy do not all come back together.</summary>
    private TimeSpan Lifetime()
        => options.Value.MaxStreamLifetime * (1 - LifetimeSpread + (2 * LifetimeSpread * Random.Shared.NextDouble()));

    private static long? Parse(string? position)
        => long.TryParse(position, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    private static SseItem<string> Event(string type, object data, long? position)
        => new(JsonSerializer.Serialize(data, JsonSerializerOptions.Web), type)
        {
            EventId = position?.ToString(CultureInfo.InvariantCulture),
        };

    private sealed record Replay(string? ResetReason, IReadOnlyList<ChangeHint> Changes);
}
