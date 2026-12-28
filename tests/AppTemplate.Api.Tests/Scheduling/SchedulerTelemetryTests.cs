using System.Diagnostics;
using System.Diagnostics.Metrics;
using AppTemplate.Api.Actions.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace AppTemplate.Api.Tests.Scheduling;

/// <summary>Every attempt of a planned run is a span linked to the trace of the execute that planned it.</summary>
public sealed class SchedulerTelemetryTests : ScheduleTestBase
{
    [Fact]
    public async Task Run_Done_EmitsSpanLinkedToThePlanningTrace()
    {
        await PlanAndWait("stamp");

        await RunScheduledAsync();

        var span = await SpanOfOnlyRun();
        span.GetTagItem("schedule.outcome").ShouldBe("done");
        span.GetTagItem("schedule.group").ShouldBe("test");
        span.GetTagItem("schedule.attempt").ShouldBe(1);
        span.GetTagItem("action.name").ShouldBe("fixture_stamp_planned_note");
        span.GetTagItem("aggregate.type").ShouldBe("Note");
        span.Status.ShouldBe(ActivityStatusCode.Unset);
        Factory.Activities.All.ShouldContain(a => a.DisplayName == "action fixture_stamp_planned_note execute" && a.TraceId == span.TraceId);
    }

    [Theory]
    [InlineData("test", "retry")]
    [InlineData("gone", "needs_attention")]
    public async Task Run_NotDone_EmitsItsOutcome(string group, string outcome)
    {
        await PlanAndWait("act_throw");
        ChangeDb(db => db.Database.ExecuteSql($"UPDATE ScheduledRuns SET \"Group\" = {group}"));

        await Factory.Services.GetRequiredService<SchedulerProcessor>().RunOnceAsync(Ct);

        var span = await SpanOfOnlyRun();
        span.GetTagItem("schedule.outcome").ShouldBe(outcome);
        span.Status.ShouldBe(ActivityStatusCode.Error);
    }

    [Fact]
    public async Task Count_OverdueRuns_ShowsThemPerGroup()
    {
        await PlanAndWait("stamp");
        Dictionary<string, (long Value, object? Group)> seen = [];
        var meters = Factory.Services.GetRequiredService<IMeterFactory>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name.StartsWith("scheduler.", StringComparison.Ordinal) && instrument.Meter.Scope == meters)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => seen[instrument.Name] = (value, tags[0].Value));
        listener.Start();

        await Factory.Services.GetRequiredService<SchedulerProcessor>().CountWaitingAsync(Ct);
        listener.RecordObservableInstruments();

        seen.ShouldHaveSingleItem().ShouldBe(new("scheduler.overdue", (1, "test")));
    }

    private async Task<Activity> SpanOfOnlyRun()
    {
        var run = await OnlyRun();
        var planned = run.PlannedBy.ShouldNotBeNull().TraceId.ShouldNotBeNull();
        return Factory.Activities.All
            .Where(a => a.DisplayName == "schedule run stamp" && a.Links.Any(l => l.Context.TraceId.ToString() == planned))
            .ToList()
            .ShouldHaveSingleItem();
    }
}
