using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AppTemplate.Api.Actions.Telemetry;

/// <summary>Open streams, what they are sent and how far the feed runs behind, on the actions meter.</summary>
public sealed class LiveUpdateMetrics
{
    /// <summary>Reset reasons: too many waiting changes, other access, a position that cannot be resumed, a feed that just started.</summary>
    internal const string Overflow = "overflow";
    internal const string AccessChanged = "access_changed";
    internal const string Position = "position";
    internal const string Startup = "startup";

    private readonly UpDownCounter<long> _streams;
    private readonly Counter<long> _hints;
    private readonly Counter<long> _replays;
    private readonly Counter<long> _resets;
    private readonly Histogram<double> _lag;

    public LiveUpdateMetrics(IMeterFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var meter = factory.Create(ActionTelemetry.Name);
        _streams = meter.CreateUpDownCounter<long>("live_updates.streams", description: "Open live update streams.");
        _hints = meter.CreateCounter<long>("live_updates.hints", description: "Change hints sent to browsers.");
        _replays = meter.CreateCounter<long>("live_updates.replays", description: "Reconnects that caught up from history.");
        _resets = meter.CreateCounter<long>("live_updates.resets", description: "Browsers told to start over, by reason.");
        _lag = meter.CreateHistogram<double>("live_updates.lag", unit: "ms", description: "Time from a change to the poll that found it.");
    }

    internal void StreamOpened() => _streams.Add(1);

    internal void StreamClosed() => _streams.Add(-1);

    internal void HintsSent(int count) => _hints.Add(count);

    internal void Replayed() => _replays.Add(1);

    internal void ResetSent(string reason) => _resets.Add(1, new TagList { { "reason", reason } });

    internal void Lag(TimeSpan lag) => _lag.Record(lag.TotalMilliseconds);
}
