using AppTemplate.Api.Actions;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OneOf;

namespace AppTemplate.Api.DemoData;

/// <param name="Added">How many steps this run did. Zero when everything was there.</param>
public sealed record DemoDataResult(int Added, string Message);

/// <summary>
/// Runs the steps of every <see cref="IDemoData"/> through their actions, each at its own moment in the past, so that
/// deadlines, history and the Activity page look as if people had worked with the app for weeks.
/// </summary>
/// <remarks>
/// <para>
/// The earlier clock belongs to a pipeline of its own, built here and given to nobody. The pipeline that serves
/// requests, handlers and jobs keeps the app's clock, also while this runs.
/// </para>
/// <para>
/// A step's key is the reference of its cause, so history knows what was done. A run skips every step up to the last
/// one it finds there: a second run adds nothing, and a run after one that stopped half-way continues.
/// </para>
/// </remarks>
internal sealed partial class DemoDataRunner(
    IEnumerable<IDemoData> sources, IServiceProvider services, IServiceScopeFactory scopes, TimeProvider time, IOptions<SettingsOptions> options,
    SchedulerProcessor scheduler, ILogger<DemoDataRunner> logger) : IDisposable
{
    public const string JobName = "demo-data";

    private const string Reason = "Demo data";
    private const int MaxAttempts = 3;

    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>One run at a time: two at once would both start at the first step.</summary>
    public async Task<OneOf<DemoDataResult, AppError>> RunAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var clock = new DemoClock(time.GetUtcNow(), options.Value.Zone);
            List<IReadOnlyList<DemoStep>> lists = [.. sources.Select(source => source.Steps(clock))];
            if (lists.SelectMany(steps => steps).CountBy(step => step.Key).FirstOrDefault(key => key.Value > 1).Key is { } twice)
            {
                throw new InvalidOperationException($"Two steps of the demo data have the key '{twice}'. History knows a step by its key alone.");
            }

            var added = 0;
            foreach (var steps in lists)
            {
                var ran = await scheduler.WhileHeldAsync(() => RunAsync(steps, ct), ct);
                if (ran.TryPickT1(out var error, out var count))
                {
                    return OneOf<DemoDataResult, AppError>.FromT1(error);
                }

                added += count;
            }

            return new DemoDataResult(added, added == 0 ? "Nothing to add: the demo data is there already, or none is defined." : $"Added the demo data in {added} steps.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async Task<OneOf<int, AppError>> RunAsync(IReadOnlyList<DemoStep> steps, CancellationToken ct)
    {
        var ids = new DemoIds();
        var last = await FindDoneAsync(steps, ids, ct);
        var clock = new StepClock();
        var pipeline = ActivatorUtilities.CreateInstance<ActionPipeline>(services, clock);
        var runner = ActivatorUtilities.CreateInstance<ActionRunner>(services, pipeline);
        var added = 0;
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];

            // Registering always runs, and changes nothing for a known login: that finds a user whom a sign-in made.
            if (i <= last && step.Action != "register_user")
            {
                continue;
            }

            clock.Now = step.At;
            var ran = await RunAsync(runner, step, ids, ct);
            if (ran.TryPickT0(out var response, out var error))
            {
                added++;
                if (step.Makes is { } type)
                {
                    ids[step.Key] = Guid.Parse(response.Aggregates.Single(a => a.Type == type).Id);
                }
            }
            else if (error is UserLoginTaken taken)
            {
                ids[step.Key] = taken.ExistingUserId.Value;
            }
            else
            {
                LogStepFailed(step.Key, error.Code, error.Message);
                return OneOf<int, AppError>.FromT1(error);
            }
        }

        return added;
    }

    /// <summary>Tries again when the outbox changed the record between the preview and the save.</summary>
    private static async Task<OneOf<ExecuteResponse, AppError>> RunAsync(ActionRunner runner, DemoStep step, DemoIds ids, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            var ran = await runner.RunAsync(step.Action, step.Input(ids), Reason, ct, Cause.Job(JobName, step.Key));
            if (ran.IsT0 || ran.AsT1 is not PreviewStale || attempt == MaxAttempts)
            {
                return ran;
            }
        }
    }

    /// <summary>Remembers the records of the steps that history knows. Answers with the index of the last one, or -1.</summary>
    private async Task<int> FindDoneAsync(IReadOnlyList<DemoStep> steps, DemoIds ids, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.History.AsNoTracking()
            .Where(h => h.CauseName == JobName && h.CauseReference != null)
            .Select(h => new { Key = h.CauseReference!, h.AggregateType, h.AggregateId })
            .ToListAsync(ct);
        var done = rows.ToLookup(r => r.Key, StringComparer.Ordinal);
        var last = -1;
        for (var i = 0; i < steps.Count; i++)
        {
            if (!done.Contains(steps[i].Key))
            {
                continue;
            }

            last = i;
            if (steps[i].Makes is { } type)
            {
                ids[steps[i].Key] = Guid.Parse(done[steps[i].Key].First(r => r.AggregateType == type).AggregateId);
            }
        }

        return last;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The demo data stopped at the step {Step}: {Code} {Detail}")]
    private partial void LogStepFailed(string step, string code, string detail);

    private sealed class StepClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
