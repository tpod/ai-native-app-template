using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace AppTemplate.Api.Actions.Telemetry;

/// <summary>Attempts of planned runs, how late they end, and how many wait, on the actions meter.</summary>
public sealed class SchedulerMetrics
{
    private readonly Counter<long> _runs;
    private readonly Histogram<double> _lateness;
    private IReadOnlyList<Measurement<long>> _overdue = [];
    private IReadOnlyList<Measurement<long>> _needsAttention = [];

    public SchedulerMetrics(IMeterFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        var meter = factory.Create(ActionTelemetry.Name);
        _runs = meter.CreateCounter<long>("scheduler.runs", description: "Attempts of planned runs, by group and outcome.");
        _lateness = meter.CreateHistogram<double>("scheduler.lateness", unit: "s", description: "Time from a run's date until it was done.");

        // Every instance counts the same table: take the highest over the instances, not the sum.
        meter.CreateObservableGauge("scheduler.overdue", () => _overdue, description: "Runs that could start and have not, by group.");
        meter.CreateObservableGauge("scheduler.needs_attention", () => _needsAttention, description: "Runs that wait for a person, by group.");
    }

    internal void Record(string group, string outcome, TimeSpan? lateness)
    {
        _runs.Add(1, new TagList { { SchedulerTelemetry.TagGroup, group }, { SchedulerTelemetry.TagOutcome, outcome } });
        if (lateness is { } value)
        {
            _lateness.Record(value.TotalSeconds, new TagList { { SchedulerTelemetry.TagGroup, group } });
        }
    }

    /// <summary>What the gauges show until the next count. A group in neither has nothing waiting.</summary>
    internal void Waiting(IReadOnlyDictionary<string, long> overdue, IReadOnlyDictionary<string, long> needsAttention)
        => (_overdue, _needsAttention) = (Measured(overdue), Measured(needsAttention));

    private static IReadOnlyList<Measurement<long>> Measured(IReadOnlyDictionary<string, long> counts)
        => [.. counts.Select(c => new Measurement<long>(c.Value, new KeyValuePair<string, object?>(SchedulerTelemetry.TagGroup, c.Key)))];
}
