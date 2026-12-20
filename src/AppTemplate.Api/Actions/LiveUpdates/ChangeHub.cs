using System.Collections.Concurrent;
using AppTemplate.Api.Actions.Telemetry;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Users;

namespace AppTemplate.Api.Actions.LiveUpdates;

/// <summary>Hands committed changes to the streams that are open on this instance.</summary>
public sealed class ChangeHub
{
    private readonly ConcurrentDictionary<ChangeSubscription, byte> _subscriptions = new();
    private readonly IServiceScopeFactory _scopes;
    private readonly IAccessGroups _accessGroups;
    private readonly TimeProvider _time;
    private readonly LiveUpdateMetrics _metrics;
    private readonly ILogger<ChangeSubscription> _logger;
    private readonly Lazy<IReadOnlyDictionary<string, AggregateReadRule>> _readRules;
    private long _position;

    public ChangeHub(
        IServiceScopeFactory scopes, IAccessGroups accessGroups, TimeProvider time, LiveUpdateMetrics metrics, ILogger<ChangeSubscription> logger)
    {
        _scopes = scopes;
        _accessGroups = accessGroups;
        _time = time;
        _metrics = metrics;
        _logger = logger;
        _readRules = new(() =>
        {
            using var scope = scopes.CreateScope();
            return AggregateReadPermissions.From(scope.ServiceProvider.GetRequiredService<AppDbContext>().Model);
        });
    }

    /// <summary>Where a stream that opens now has to resume later.</summary>
    public long Position => Volatile.Read(ref _position);

    public int SubscriptionCount => _subscriptions.Count;

    /// <summary>Who may read each aggregate type a browser can follow, by name. Keys ignore case.</summary>
    public IReadOnlyDictionary<string, AggregateReadRule> ReadRules => _readRules.Value;

    /// <summary>
    /// Starts collecting changes. The subscription sees nothing until <see cref="ChangeSubscription.RefreshAccessAsync"/>
    /// has loaded what its user may see.
    /// </summary>
    /// <param name="types">Aggregate type names as in the model, or null for every type the user may read.</param>
    public ChangeSubscription Subscribe(CallerIdentity identity, IReadOnlySet<string>? types)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var subscription = new ChangeSubscription(identity, types, ReadRules, Position, _scopes, _time, _metrics, _logger, Remove);
        _subscriptions.TryAdd(subscription, 0);
        _metrics.StreamOpened();
        return subscription;
    }

    /// <summary>Every open subscription, for the first poll, which cannot tell what changed before it.</summary>
    internal IReadOnlyList<ChangeSubscription> All => [.. _subscriptions.Keys];

    /// <summary>The subscriptions whose user may see something else after these changes.</summary>
    public IReadOnlyList<ChangeSubscription> AffectedBy(IReadOnlyList<ChangeRow> rows)
        => [.. _subscriptions.Keys.Where(s => rows.Any(row => MayChangeAccess(row, s.Identity)))];

    /// <summary>Whether this change can alter what the user may see: it is about the user, or about who is in which group.</summary>
    public bool MayChangeAccess(ChangeRow row, CallerIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(identity);
        return _accessGroups.ChangedBy.Contains(row.AggregateType)
            || (row.AggregateType == nameof(User) && row.AggregateId == identity.UserId.Value.ToString("D"));
    }

    /// <param name="position">The feed's new position. Publish on every poll, also without rows, to move it forward.</param>
    public void Publish(IReadOnlyList<ChangeRow> rows, long position)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Volatile.Write(ref _position, position);
        foreach (var subscription in _subscriptions.Keys)
        {
            subscription.Offer(rows, position);
        }
    }

    /// <summary>Tells every open stream that it may have missed changes.</summary>
    internal void ResetAll(string reason)
    {
        foreach (var subscription in _subscriptions.Keys)
        {
            subscription.Reset(ResetKind.Keep, reason);
        }
    }

    private void Remove(ChangeSubscription subscription)
    {
        if (_subscriptions.TryRemove(subscription, out _))
        {
            _metrics.StreamClosed();
        }
    }
}
