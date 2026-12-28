using System.Text.Json.Nodes;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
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
    TimeProvider time,
    IOptions<SchedulerOptions> options,
    ILogger<SchedulerProcessor> logger)
{
    private const int MaxDrainRounds = 1000;

    private SchedulerOptions Options => options.Value;

    /// <summary>Claims one batch of each group and runs it, one run after the other. Returns the number of runs claimed.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var claimed = 0;
        foreach (var group in catalog.Groups)
        {
            var runs = await ClaimAsync(group.Name, ct);
            claimed += runs.Count;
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
        }

        return claimed;
    }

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

    private async Task<IReadOnlyList<ScheduledRun>> ClaimAsync(string group, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ScheduledRunStore>();
        var now = time.GetUtcNow();
        var ids = await store.ClaimAsync(group, Options.BatchSize, Options.BatchSize, now, now + Options.LeaseDuration, ct);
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
            LogClaimLost(run.Id, run.Action);
            return;
        }

        if (await ExecuteAsync(run, ct) is { } error)
        {
            await store.FailAsync(run.Id, run.Attempts, "internal.unexpected", error, time.GetUtcNow() + Options.BackoffBase, ct);
        }
    }

    private async Task<string?> ExecuteAsync(ScheduledRun run, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Options.RunTimeout);
        try
        {
            OneOf<ExecuteResponse, AppError> result;

            // WaitAsync stops waiting at the timeout even when the action ignores its token. Leaving the scope then keeps
            // the call it left behind from saving.
            using (CauseScope.Enter(Cause.Schedule(run.Purpose, run.Id, run.PlannedByHistoryId, run.DueAt)))
            {
                result = await runner.RunScheduledAsync(
                    catalog.FindByStoredName(run.Action)!.Action, JsonNode.Parse(run.Input)!.AsObject(), run.Why, new ScheduledAttempt(run.Id, run.Attempts), timeout.Token)
                    .WaitAsync(timeout.Token);
            }

            return result.TryPickT1(out var error, out _) ? error.Message : null;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            return $"Timed out after {Options.RunTimeout}.";
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Planned run {RunId} of {Action} failed before it could settle; it is taken over when its lease expires")]
    private partial void LogNotSettled(Exception exception, Guid runId, string action);

    [LoggerMessage(Level = LogLevel.Information, Message = "Planned run {RunId} of {Action} is no longer claimed by this worker; it was changed or taken over")]
    private partial void LogClaimLost(Guid runId, string action);
}
