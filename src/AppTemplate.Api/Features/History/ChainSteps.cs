using System.Text.Json;
using AppTemplate.Api.Actions;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace AppTemplate.Api.Features.History;

/// <summary>
/// Finds what a chain set off that is not a change: handlers that have not finished, and planned runs. The number of
/// queries is the same for a chain of any length.
/// </summary>
internal static class ChainSteps
{
    internal const string HandlerPrefix = "handler:";

    private const string ScheduleRead = "schedule.read";
    private const string OutboxRead = "outbox.read";

    // The [Event] names of ScheduledRunEvents, which never change.
    private const string RunPlanned = "schedule.run_planned";
    private const string RunMoved = "schedule.run_moved";
    private const string RunCancelled = "schedule.run_cancelled";
    private const string RunNeedsAttention = "schedule.run_needs_attention";

    private static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web);

    /// <summary>Every step of the whole chain, by the execute it hangs on.</summary>
    public static async Task<ILookup<Guid, ChainStepDto>> FindAsync(Guid chain, ActionContext ctx)
    {
        List<PlacedStep> steps = [.. await HandlersAsync(chain, ctx), .. await RunsAsync(chain, ctx)];
        var visible = await HistoryVisibility.VisibleIdsAsync(ctx, [.. steps.Select(s => s.EntryId).Distinct()]);
        return steps.ToLookup(s => s.ExecutionId, s => visible.Contains(s.EntryId) ? Limit(s.Step, ctx.User) : Hide(s.Step));
    }

    /// <summary>The step without the texts this user may not read. Null is the system, which may read all.</summary>
    /// <remarks>The scheduler and the outbox keep these texts out of history, because they can hold values of the record.</remarks>
    internal static ChainStepDto Limit(ChainStepDto step, CurrentUser? user)
    {
        if (user is null || user.Can(step.Kind == ChainStepKind.Run ? ScheduleRead : OutboxRead))
        {
            return step;
        }

        return step with { Why = null, Error = null };
    }

    private static ChainStepDto Hide(ChainStepDto step) => new(step.Kind, step.State, true, null, null, null, null, null, null, null, null, null, null);

    /// <summary>
    /// The deliveries to handlers that are not done. Publishers and webhooks change nothing in this app, so nothing in the
    /// chain can follow from them.
    /// </summary>
    private static async Task<IEnumerable<PlacedStep>> HandlersAsync(Guid chain, ActionContext ctx)
    {
        var open = await ctx.Db.OutboxDeliveries.AsNoTracking()
            .Where(d => (d.HistoryEntry.CorrelationId == chain || d.HistoryEntry.ExecutionId == chain)
                && d.Status != OutboxStatus.Done && d.Subscriber.StartsWith(HandlerPrefix))
            .OrderBy(d => d.Id)
            .Select(d => new { d.HistoryEntryId, d.HistoryEntry.ExecutionId, d.Subscriber, d.Status, d.Attempts, d.NextAttemptAt, d.LastError })
            .ToListAsync(ctx.CancellationToken);
        return open.Select(d =>
        {
            var state = d.Status switch
            {
                OutboxStatus.Dead => ChainStepState.GaveUp,
                OutboxStatus.Pending when d.Attempts > 0 => ChainStepState.Retrying,
                _ => ChainStepState.Working,
            };
            return new PlacedStep(d.HistoryEntryId, d.ExecutionId, new ChainStepDto(
                ChainStepKind.Handler, state, false, d.Subscriber[HandlerPrefix.Length..], null, null, null, null,
                state == ChainStepState.Retrying ? d.NextAttemptAt : null, null, null, d.LastError, null));
        });
    }

    /// <summary>A step for each run that a change of the chain planned or moved, unless the run made a change itself.</summary>
    private static async Task<List<PlacedStep>> RunsAsync(Guid chain, ActionContext ctx)
    {
        var ct = ctx.CancellationToken;
        var inChain = await ReadAsync(
            GetHistoryChain.ChainRows(chain, ctx).Where(h => h.EventType == RunPlanned || h.EventType == RunMoved || h.EventType == RunNeedsAttention), ct);
        List<RunEntry> plans = [.. inChain.Where(e => e.EventType != RunNeedsAttention)];
        if (plans.Count == 0)
        {
            return [];
        }

        // What happened to those runs later, in any chain. It is read from history, because the row of a run that is over
        // is deleted after a while.
        List<string> types = [.. plans.Select(e => e.AggregateType).Distinct()];
        List<string> ids = [.. plans.Select(e => e.AggregateId).Distinct()];
        var first = plans[0].Id;
        var endings = (await ReadAsync(
                ctx.Db.History.AsNoTracking().Where(h => types.Contains(h.AggregateType) && ids.Contains(h.AggregateId) && h.Id > first
                    && (h.EventType == RunMoved || h.EventType == RunCancelled)), ct))
            .ToLookup(e => e.Run.RunId);

        List<Guid> runIds = [.. plans.Select(e => e.Run.RunId).Distinct()];
        var runs = await ctx.Db.ScheduledRuns.AsNoTracking().Where(r => runIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        List<Guid> executions = [.. runs.Values.Select(r => r.ExecutionId).OfType<Guid>()];
        var withChange = (await ctx.Db.History.AsNoTracking()
            .Where(h => executions.Contains(h.ExecutionId)).Select(h => h.ExecutionId).Distinct().ToListAsync(ct)).ToHashSet();
        var ended = plans.Select(plan => endings[plan.Run.RunId].FirstOrDefault(e => e.Id > plan.Id)).ToList();
        var endedBy = await EndedByAsync(ended, ctx);

        List<PlacedStep> steps = [];
        foreach (var (plan, ending) in plans.Zip(ended))
        {
            // Moved by a change of this chain: that change has the run's step.
            if (ending is { EventType: RunMoved } && ending.IsIn(chain))
            {
                continue;
            }

            var step = ending is not null ? Ended(plan, ending, endedBy[ending.Id])
                : runs.TryGetValue(plan.Run.RunId, out var run) ? OfRow(run, withChange)
                : null;
            if (step is null)
            {
                continue;
            }

            // The newest change about the run says where it stands: the one that asks for attention, when there is one.
            var place = inChain.LastOrDefault(e => e.EventType == RunNeedsAttention && e.Run.RunId == plan.Run.RunId
                && e.Id > plan.Id && (ending is null || e.Id < ending.Id)) ?? plan;
            steps.Add(new PlacedStep(place.Id, place.ExecutionId, step));
        }

        return steps;
    }

    private static ChainStepDto Ended(RunEntry plan, RunEntry ending, ChainStepEndDto endedBy) => new(
        ChainStepKind.Run, ending.EventType == RunMoved ? ChainStepState.Moved : ChainStepState.CalledOff, false,
        plan.Run.Purpose, plan.Run.Action, plan.Run.RunId, plan.Run.DueAt, plan.Run.DueRule, null, null, null, null, endedBy);

    /// <summary>The step of a run that nobody moved or called off; null when it made a change, which is then in the chain.</summary>
    private static ChainStepDto? OfRow(ScheduledRun run, HashSet<Guid> withChange)
    {
        ChainStepState? state = run.State switch
        {
            RunState.Planned => ChainStepState.Planned,
            RunState.Paused => ChainStepState.Paused,
            RunState.NeedsAttention => ChainStepState.NeedsAttention,
            RunState.Done when run.ExecutionId is { } execution && !withChange.Contains(execution) => ChainStepState.Done,
            _ => null,
        };
        return state is null ? null : new ChainStepDto(
            ChainStepKind.Run, state.Value, false, run.Purpose, run.Action, run.Id, run.DueAt, run.DueRule,
            run.State == RunState.Planned && run.ReadyAt != run.DueAt ? run.ReadyAt : null,
            run.Why, run.LastErrorCode, run.LastError, null);
    }

    private static async Task<Dictionary<long, ChainStepEndDto>> EndedByAsync(IEnumerable<RunEntry?> ended, ActionContext ctx)
    {
        List<RunEntry> endings = [.. ended.OfType<RunEntry>().DistinctBy(e => e.Id)];
        List<UserId> users = [.. endings.Select(e => e.UserId).OfType<Guid>().Distinct().Select(UserId.From)];
        var names = await ctx.Db.Users.AsNoTracking().Where(u => users.Contains(u.Id)).ToDictionaryAsync(u => u.Id.Value, u => u.Name.Value, ctx.CancellationToken);
        var agents = await HistoryEntryDtos.AgentNamesAsync(endings.Select(e => e.AgentConnectionId), ctx);
        return endings.ToDictionary(e => e.Id, e => new ChainStepEndDto(
            e.CorrelationId ?? e.ExecutionId, e.ExecutionId, e.OccurredAt,
            e.UserId, e.UserId is { } user ? names.GetValueOrDefault(user) : null,
            e.AgentConnectionId is { } agent ? agents.GetValueOrDefault(agent) : null));
    }

    private static async Task<List<RunEntry>> ReadAsync(IQueryable<HistoryEntry> rows, CancellationToken ct)
        => [.. (await rows.OrderBy(h => h.Id).ToListAsync(ct)).Select(h => new RunEntry(
            h.Id, h.EventType, h.AggregateType, h.AggregateId, h.ExecutionId, h.CorrelationId, h.OccurredAt, h.UserId, h.AgentConnectionId,
            JsonSerializer.Deserialize<RunPayload>(h.Payload, PayloadJson)!))];

    /// <summary>What the events about a planned run have in common.</summary>
    private sealed record RunPayload(Guid RunId, string Action, string Purpose, DateTimeOffset? DueAt, string? DueRule);

    private sealed record RunEntry(
        long Id, string EventType, string AggregateType, string AggregateId, Guid ExecutionId, Guid? CorrelationId, DateTimeOffset OccurredAt,
        Guid? UserId, Guid? AgentConnectionId, RunPayload Run)
    {
        public bool IsIn(Guid chain) => CorrelationId == chain || ExecutionId == chain;
    }

    /// <param name="EntryId">The history row it hangs on: whoever may see that row may see the step.</param>
    private sealed record PlacedStep(long EntryId, Guid ExecutionId, ChainStepDto Step);
}
