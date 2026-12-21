using AppTemplate.Api.Actions.Telemetry;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;

namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>
/// The changes waiting for one stream, limited to what its user may see. Waiting changes are merged per aggregate, so a
/// slow browser gets the newest version once instead of a queue of old ones.
/// </summary>
public sealed partial class ChangeSubscription : IDisposable
{
    /// <summary>With more waiting aggregates than this, the browser is told to start over.</summary>
    public const int MaxPending = 1000;

    // Guards everything below it. Position and waiting changes move together, so no batch carries a position past a
    // change that has not been delivered.
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Type, string Id), int> _pending = [];
    private readonly SemaphoreSlim _ready = new(0, 1);
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private readonly IReadOnlySet<string>? _types;
    private readonly IReadOnlyDictionary<string, AggregateReadRule> _readRules;
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly LiveUpdateMetrics _metrics;
    private readonly ILogger _logger;
    private readonly Action<ChangeSubscription> _onDispose;
    private RecordAccess? _access;
    private ResetKind _reset;
    private long _position;
    private bool _closed;

    internal ChangeSubscription(
        CallerIdentity identity,
        IReadOnlySet<string>? types,
        IReadOnlyDictionary<string, AggregateReadRule> readRules,
        long position,
        IServiceScopeFactory scopes,
        TimeProvider time,
        LiveUpdateMetrics metrics,
        ILogger logger,
        Action<ChangeSubscription> onDispose)
    {
        Identity = identity;
        _types = types;
        _readRules = readRules;
        _position = position;
        _scopes = scopes;
        _time = time;
        _metrics = metrics;
        _logger = logger;
        _onDispose = onDispose;
    }

    public CallerIdentity Identity { get; }

    /// <summary>Null until the first refresh; the subscription then sees nothing.</summary>
    public RecordAccess? Access
    {
        get
        {
            lock (_lock)
            {
                return _access;
            }
        }
    }

    /// <summary>
    /// Reads what the user may see now. When it differs from before, everything waiting is replaced by
    /// <see cref="ResetKind.Clear"/>. One at a time, so an older answer never replaces a newer one.
    /// </summary>
    /// <returns>False when the subscription closed, because the user is gone or the access could not be read.</returns>
    public async Task<bool> RefreshAccessAsync(CancellationToken ct)
    {
        await _refreshing.WaitAsync(ct);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            if (await scope.ServiceProvider.GetRequiredService<RecordAccessLoader>().LoadAsync(Identity, ct) is not { } access)
            {
                Close();
                return false;
            }

            lock (_lock)
            {
                var changed = _access is not null && !_access.SameAs(access);
                _access = access;
                if (changed)
                {
                    SetReset(ResetKind.Clear, LiveUpdateMetrics.AccessChanged);
                }

                return !_closed;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Whatever went wrong, the stream must not continue with access the user may have lost.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogRefreshFailed(_logger, ex);
            Close();
            return false;
        }
        finally
        {
            _refreshing.Release();
        }
    }

    /// <summary>Whether the stream follows the row's type and its user may see the record, or could before this change.</summary>
    public bool CanSee(ChangeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (Access is not { } access || _types?.Contains(row.AggregateType) == false)
        {
            return false;
        }

        // A type that no longer exists has no rule, and then only administrators may read it. A grouped type's row with no
        // stored groups (null, not empty) dates from before the type had groups: as in get_history, only for who sees
        // every group.
        var rule = _readRules.GetValueOrDefault(row.AggregateType);
        return access.CanSee(rule?.Permission, row.AccessGroups, row.PreviousAccessGroups)
            && (row.AccessGroups is not null || rule is not { IsGrouped: true } || access.Groups is null);
    }

    /// <summary>Waits for a change, a reset or the heartbeat. Null means the subscription is closed.</summary>
    public async ValueTask<ChangeBatch?> ReadAsync(TimeSpan heartbeat, CancellationToken ct)
    {
        using var timer = new CancellationTokenSource(heartbeat, _time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(timer.Token, ct);
        try
        {
            await _ready.WaitAsync(either.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // The heartbeat is due.
        }

        lock (_lock)
        {
            if (_closed)
            {
                return null;
            }

            // A change that came between the wait and the lock is part of this batch, so take its signal too.
            _ready.Wait(0, CancellationToken.None);
            var batch = new ChangeBatch([.. _pending.Select(p => new ChangeHint(p.Key.Type, p.Key.Id, p.Value))], _reset, _position);
            _pending.Clear();
            _reset = ResetKind.None;
            _metrics.HintsSent(batch.Changes.Count);
            return batch;
        }
    }

    /// <summary>Ends the stream. The browser connects again and is checked again.</summary>
    public void Close()
    {
        lock (_lock)
        {
            _closed = true;
            _pending.Clear();
            Signal();
        }
    }

    public void Dispose()
    {
        Close();
        _onDispose(this);
    }

    internal void Offer(IReadOnlyList<ChangeRow> rows, long position)
    {
        lock (_lock)
        {
            _position = position;
            if (_closed)
            {
                return;
            }

            foreach (var row in rows.Where(CanSee))
            {
                // The browser reads everything again after a reset, which includes this change.
                if (_reset != ResetKind.None)
                {
                    return;
                }

                var key = (row.AggregateType, row.AggregateId);
                _pending[key] = Math.Max(row.AggregateVersion, _pending.GetValueOrDefault(key));
                Signal();
                if (_pending.Count > MaxPending)
                {
                    SetReset(ResetKind.Keep, LiveUpdateMetrics.Overflow);
                }
            }
        }
    }

    internal void Reset(ResetKind kind, string reason)
    {
        lock (_lock)
        {
            SetReset(kind, reason);
        }
    }

    // Both below need the lock.
    private void SetReset(ResetKind kind, string reason)
    {
        _pending.Clear();
        _reset = kind > _reset ? kind : _reset;
        _metrics.ResetSent(reason);
        Signal();
    }

    private void Signal()
    {
        if (_ready.CurrentCount == 0)
        {
            _ready.Release();
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not reload a stream's access; the stream is closed")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);
}
