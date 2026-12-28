using System.Diagnostics;
using AppTemplate.Api.Actions.Telemetry;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Scheduling;
using Microsoft.Extensions.Options;
using OneOf;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// Claims due runs and executes each through <see cref="ActionRunner"/>, whose save marks the run as done together with
/// its effect. Only a run that did not succeed is settled here. The background <see cref="SchedulerWorker"/> calls
/// <see cref="RunOnceAsync"/> in a loop; tests call <see cref="DrainAsync"/>.
/// </summary>
public sealed partial class SchedulerProcessor(
    IServiceScopeFactory scopes,
    ScheduleCatalog catalog,
    ActionRunner runner,
    SchedulerMetrics metrics,
    TimeProvider time,
    IOptions<SchedulerOptions> options,
    ILogger<SchedulerProcessor> logger) : IDisposable
{
    private const int MaxDrainRounds = 1000;
    private const string FlagAction = "flag_scheduled_run";

    /// <summary>The code of a failure that is no <see cref="AppError"/>: an exception or a timeout.</summary>
    private const string UnexpectedCode = "internal.unexpected";

    /// <summary>The code of a run that this build has no action, input version or group for.</summary>
    private const string CannotRunCode = "schedule.cannot_run";

    /// <summary>How long to wait when a run needs attention and even saying so failed.</summary>
    private static readonly TimeSpan FlagRetry = TimeSpan.FromHours(1);

    private readonly SemaphoreSlim _gate = new(1, 1);

    private SchedulerOptions Options => options.Value;

    /// <summary>Claims one batch of each group and runs it, one run after the other. Returns the number of runs claimed.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var claimed = await RunBatchAsync(await ClaimUndeclaredAsync(ct), ct);
            foreach (var group in catalog.Groups)
            {
                claimed += await RunBatchAsync(await ClaimAsync(group, ct), ct);
            }

            return claimed;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Starts nothing in this process while <paramref name="work"/> runs. For demo data, whose steps are in the past: what
    /// one step plans is overdue at once, until a later step cancels it.
    /// </summary>
    internal async Task<T> WhileHeldAsync<T>(Func<Task<T>> work, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await work();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Counts the runs that wait, for the gauges. The worker calls it once a minute.</summary>
    public async Task CountWaitingAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var (overdue, needsAttention) = await scope.ServiceProvider.GetRequiredService<ScheduledRunStore>().CountWaitingAsync(time.GetUtcNow(), ct);
        metrics.Waiting(overdue, needsAttention);
    }

    public void Dispose() => _gate.Dispose();

    /// <summary>Runs <see cref="RunOnceAsync"/> until nothing is due. Returns the total runs claimed.</summary>
    /// <exception cref="InvalidOperationException">Still claiming after 1000 rounds: a run that never settles.</exception>
    public async Task<int> DrainAsync(CancellationToken ct)
    {
        var total = 0;
        for (var round = 0; round < MaxDrainRounds; round++)
        {
            var claimed = await RunOnceAsync(ct);
            if (claimed == 0)
            {
                return total;
            }

            total += claimed;
        }

        throw new InvalidOperationException($"The schedule still had due runs after {MaxDrainRounds} rounds.");
    }

    private async Task<int> RunBatchAsync(IReadOnlyList<ScheduledRun> runs, CancellationToken ct)
    {
        foreach (var run in runs)
        {
            try
            {
                await RunAsync(run, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
#pragma warning disable CA1031 // One run's unexpected failure must not stop the rest of the batch.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                // The run stays claimed; when its lease expires it is taken over, which counts as a failure.
                LogNotSettled(ex, run.Id, run.Action);
            }
        }

        return runs.Count;
    }

    /// <summary>Runs whose group this build does not have. They cannot run, so no limit applies: they are only flagged.</summary>
    private async Task<IReadOnlyList<ScheduledRun>> ClaimUndeclaredAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScheduledRunStore>();
        var now = time.GetUtcNow();
        List<Guid> ids = [];
        foreach (var group in await store.OtherDueGroupsAsync([.. catalog.Groups.Select(g => g.Name)], now, ct))
        {
            ids.AddRange(await store.ClaimAsync(group, Options.BatchSize, Options.BatchSize, now, now + Options.LeaseDuration, ct));
        }

        return ids.Count == 0 ? [] : await store.LoadAsync(ids, ct);
    }

    private async Task<IReadOnlyList<ScheduledRun>> ClaimAsync(ScheduleGroup group, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScheduledRunStore>();
        var now = time.GetUtcNow();
        if (!await store.AnyDueAsync(group.Name, now, ct))
        {
            return [];
        }

        // Read the way an action reads them, so a planned change or a value outside the range counts the same here.
        var settings = new SettingReader(new ActionContext(scope.ServiceProvider.GetRequiredService<AppDbContext>(), time, replayIds: null, ct));
        var perHour = (await settings.Get(group.PerHour)).Value;
        int? perDay = group.PerDay is { } daily ? (await settings.Get(daily)).Value : null;
        var ids = await store.ClaimWithinLimitAsync(group.Name, perHour, perDay, Options.BatchSize, now, now + Options.LeaseDuration, ct);
        return ids.Count == 0 ? [] : await store.LoadAsync(ids, ct);
    }

    /// <summary>Host cancellation settles nothing: the run stays claimed until its lease expires.</summary>
    private async Task RunAsync(ScheduledRun run, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScheduledRunStore>();

        // The batch's lease ran from claim time; a run late in a slow batch may have lost it, or a person changed it.
        if (await store.RenewLeaseAsync(run.Id, run.Attempts, time.GetUtcNow() + Options.LeaseDuration, ct) == 0)
        {
            if (await store.GiveBackAsync(run.Id, run.Attempts, ct) > 0)
            {
                LogGroupStopped(run.Id, run.Action, run.Group);
            }
            else
            {
                LogClaimLost(run.Id, run.Action);
            }

            return;
        }

        using var activity = StartRun(run);

        // Only a worker that crashed or hung leaves a claimed run with this many failures: any other failure is settled below.
        var failure = run.Failures >= Options.MaxFailures
            ? new RunFailure(UnexpectedCode, $"Did not finish {run.Failures} times.")
            : await ExecuteAsync(run, ct);
        var outcome = failure is null ? SchedulerTelemetry.OutcomeDone : await SettleAsync(store, run, failure, ct);

        activity?.SetTag(SchedulerTelemetry.TagOutcome, outcome);
        if (failure is not null)
        {
            activity?.SetStatus(ActivityStatusCode.Error, failure.Code);
        }

        metrics.Record(run.Group, outcome, failure is null ? time.GetUtcNow() - run.DueAt : null);
    }

    private static Activity? StartRun(ScheduledRun run)
    {
        ActivityLink[]? links = null;
        if (run.PlannedBy?.TraceId is { Length: 32 } traceId && traceId.All(char.IsAsciiHexDigitLower))
        {
            // History keeps only the trace id, so the link points at the trace rather than a specific span.
            links = [new ActivityLink(new ActivityContext(ActivityTraceId.CreateFromString(traceId), default, ActivityTraceFlags.None))];
        }

        var activity = ActionTelemetry.Source.StartActivity(
            SchedulerTelemetry.SpanPrefix + run.Purpose, ActivityKind.Consumer, parentContext: default, links: links);
        activity?.SetTag(SchedulerTelemetry.TagRunId, run.Id)
            .SetTag(SchedulerTelemetry.TagGroup, run.Group)
            .SetTag(SchedulerTelemetry.TagAttempt, run.Attempts)
            .SetTag(ActionTelemetry.TagName, run.Action)
            .SetTag(ActionTelemetry.TagAggregateType, run.SubjectType);
        return activity;
    }

    /// <summary>Tries again later, waits for a business rule or asks for attention, by what went wrong. Returns which.</summary>
    private async Task<string> SettleAsync(ScheduledRunStore store, ScheduledRun run, RunFailure failure, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        if (failure.MayPass)
        {
            var failures = run.Failures + 1;
            if (failures < Options.MaxFailures)
            {
                var wait = RetryBackoff.After(failures, Options.BackoffBase, Options.BackoffCap);
                await store.FailAsync(run.Id, run.Attempts, failure.Code, failure.Message, now + wait, ct);
                return SchedulerTelemetry.OutcomeRetry;
            }
        }
        else if (failure.RetryAfter is { } retryAfter && retryAfter > now && retryAfter <= run.DueAt + Options.RuleWaitLimit)
        {
            await store.WaitAsync(run.Id, run.Attempts, failure.Code, failure.Message, retryAfter, ct);
            return SchedulerTelemetry.OutcomeWait;
        }

        await FlagAsync(store, run, failure, ct);
        return SchedulerTelemetry.OutcomeNeedsAttention;
    }

    private async Task FlagAsync(ScheduledRunStore store, ScheduledRun run, RunFailure failure, CancellationToken ct)
    {
        OneOf<ExecuteResponse, AppError> flagged;
        using (CauseScope.Enter(CauseOf(run)))
        {
            flagged = await runner.RunAsync(FlagAction, new { runId = run.Id, attempt = run.Attempts, errorCode = failure.Code, error = failure.Message }, reason: null, ct);
        }

        if (flagged.TryPickT1(out var error, out _))
        {
            // When a person changed the run meanwhile, this matches no row and their change stands.
            if (await store.WaitAsync(run.Id, run.Attempts, failure.Code, failure.Message, time.GetUtcNow() + FlagRetry, ct) > 0)
            {
                LogNotFlagged(run.Id, run.Action, failure.Code, error.Code);
            }

            return;
        }

        LogNeedsAttention(run.Id, run.Action, failure.Code);
    }

    /// <summary>Null when the run is done, or what went wrong.</summary>
    private async Task<RunFailure?> ExecuteAsync(ScheduledRun run, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Options.RunTimeout);
        try
        {
            if (!catalog.Resolve(run).TryPickT0(out var call, out var obstacle))
            {
                return new RunFailure(CannotRunCode, obstacle);
            }

            OneOf<ExecuteResponse, AppError> result;

            // WaitAsync stops waiting at the timeout even when the action ignores its token. Leaving the scope then keeps
            // the call it left behind from saving.
            using (CauseScope.Enter(CauseOf(run)))
            {
                result = await runner.RunScheduledAsync(call.Action, call.Input, run.Why, new ScheduledAttempt(run.Id, run.Attempts), timeout.Token)
                    .WaitAsync(timeout.Token);
            }

            return result.Match(_ => null, FailureOf);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return new RunFailure(UnexpectedCode, $"Timed out after {Options.RunTimeout}.", MayPass: true);
        }
#pragma warning disable CA1031 // An action's failure is recorded on its run; it must not stop the batch.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // The message can repeat the input, which nobody may read back from the run. It goes to the log only.
            LogRunThrew(ex, run.Id, run.Action);
            return new RunFailure(UnexpectedCode, ex.GetType().Name, MayPass: true);
        }
    }

    private static RunFailure? FailureOf(AppError error) => error switch
    {
        PreviewStale => new(error.Code, error.Message, MayPass: true),
        RuleBlocked blocked => new(error.Code, error.Message, RetryAfter: blocked.RetryAfter),
        RuleAcknowledgementRequired soft => new(error.Code, error.Message, RetryAfter: soft.RetryAfter),
        _ => new(error.Code, error.Message),
    };

    private static Cause CauseOf(ScheduledRun run) => Cause.Schedule(run.Purpose, run.Id, run.PlannedByHistoryId, run.DueAt);

    /// <summary>Why a run did not succeed.</summary>
    /// <param name="MayPass">Another try can succeed without anybody doing something.</param>
    /// <param name="RetryAfter">When the business rules that stopped it no longer apply, if that is known.</param>
    private sealed record RunFailure(string Code, string Message, bool MayPass = false, DateTimeOffset? RetryAfter = null);

    [LoggerMessage(Level = LogLevel.Error, Message = "Planned run {RunId} of {Action} failed before it could settle; it is taken over when its lease expires")]
    private partial void LogNotSettled(Exception exception, Guid runId, string action);

    [LoggerMessage(Level = LogLevel.Information, Message = "Planned run {RunId} of {Action} is no longer claimed by this worker; it was changed or taken over")]
    private partial void LogClaimLost(Guid runId, string action);

    [LoggerMessage(Level = LogLevel.Information, Message = "Planned run {RunId} of {Action} did not start, because the group {Group} was stopped")]
    private partial void LogGroupStopped(Guid runId, string action, string group);

    [LoggerMessage(Level = LogLevel.Error, Message = "Planned run {RunId} of {Action} threw")]
    private partial void LogRunThrew(Exception exception, Guid runId, string action);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Planned run {RunId} of {Action} needs attention: {ErrorCode}")]
    private partial void LogNeedsAttention(Guid runId, string action, string errorCode);

    [LoggerMessage(Level = LogLevel.Error, Message = "Planned run {RunId} of {Action} failed with {ErrorCode} and could not be marked for attention: {FlagErrorCode}. It is tried again in an hour")]
    private partial void LogNotFlagged(Guid runId, string action, string errorCode, string flagErrorCode);
}
