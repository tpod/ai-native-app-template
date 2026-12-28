using System.Text.Json;
using System.Text.RegularExpressions;
using AppTemplate.Api.Actions.Preview;
using AppTemplate.Api.Data;
using AppTemplate.Api.Settings;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Scheduling;
using FluentValidation;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTemplate.Api.Actions.Scheduling;

/// <summary>
/// Adds, moves and cancels planned runs in the save of the action that is running. A wrong plan is a programming error,
/// so it throws and nothing is saved.
/// </summary>
internal sealed partial class RunPlanner(ActionContext ctx, IServiceProvider services)
{
    private readonly ScheduleCatalog _catalog = services.GetRequiredService<ScheduleCatalog>();

    public async Task PlanAsync(IAggregateRoot subject, object input, RunPlan plan)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(plan);
        var (type, id) = KeyOf(subject);
        if (ctx.Db.Entry(subject).State == EntityState.Deleted)
        {
            throw new InvalidOperationException($"{type} {id} is being deleted, so nothing can be planned for it.");
        }

        CheckPlan(plan);
        var action = _catalog.FindByInput(input.GetType()) ?? throw new InvalidOperationException(
            $"No action that can be planned takes {input.GetType().Name}. Mark the action with [Schedulable(1)].");
        await ValidateAsync(action, input);

        var due = plan.Due.Resolve(ctx.Time.GetUtcNow(), services.GetRequiredService<IOptions<SettingsOptions>>().Value.TimeZone);
        if (due.Rule.Length > ScheduledRun.DueRuleMaxLength)
        {
            throw new InvalidOperationException($"The rule of the date is longer than {ScheduledRun.DueRuleMaxLength} characters: \"{due.Rule}\".");
        }

        var call = new ScheduledCall(
            action.Action.Name, action.Version, JsonSerializer.Serialize(input, input.GetType(), services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions),
            plan.Group.Name, plan.Why, due.At, due.Rule, due.LocalTime, due.Zone, plan.OnPause);
        DateTimeOffset? shownDue = plan.Due.FollowsClock ? null : due.At;

        var run = await FindOpenAsync(type, id, plan.Purpose);
        if (run is null)
        {
            run = ScheduledRun.Plan(ctx.NewId(), type, id, plan.Purpose, call);
            ctx.Db.Add(run);
            subject.RaiseFrameworkEvent(new ScheduledRunPlanned(run.Id, run.Action, run.Purpose, shownDue, run.DueRule));
        }
        else if (run.Replan(call))
        {
            subject.RaiseFrameworkEvent(new ScheduledRunMoved(run.Id, run.Action, run.Purpose, shownDue, run.DueRule));
        }
        else
        {
            return;
        }

        await PauseWithRecordAsync(run);
        ctx.Withhold(run, nameof(ScheduledRun.Input));
        if (plan.Due.FollowsClock)
        {
            ctx.ShowWhenSaved(run, nameof(ScheduledRun.DueAt));
        }
    }

    /// <summary>
    /// Pauses a run that was just planned, moved or retried when its record is paused. The caller changes the record too,
    /// so a pause or a resume at the same moment conflicts.
    /// </summary>
    public async Task PauseWithRecordAsync(ScheduledRun run)
    {
        if (await FindPauseAsync(run.SubjectType, run.SubjectId) is not null)
        {
            run.Pause(ctx.Time.GetUtcNow());
        }
    }

    /// <summary>Cancels the open runs of a record that is being deleted, and ends its pause.</summary>
    public async Task ForgetAsync(IAggregateRoot subject)
    {
        await CancelAsync(subject, purpose: null);
        var (type, id) = KeyOf(subject);
        if (await FindPauseAsync(type, id) is { } pause)
        {
            ctx.Db.Remove(pause);
        }
    }

    /// <summary>Cancels the record's open runs, all or those of one purpose, except the run that is executing now.</summary>
    public async Task CancelAsync(IAggregateRoot subject, string? purpose)
    {
        var (type, id) = KeyOf(subject);
        await ctx.Db.ScheduledRuns
            .Where(r => r.SubjectType == type && r.SubjectId == id && r.OpenKey != null && (purpose == null || r.Purpose == purpose))
            .LoadAsync(ctx.CancellationToken);

        // From the tracker, so a run planned earlier in this call counts too. By id, so preview and execute agree.
        var open = ctx.Db.ScheduledRuns.Local
            .Where(r => r.IsOpen && r.SubjectType == type && r.SubjectId == id && (purpose is null || r.Purpose == purpose) && r.Id != ctx.ScheduledRunId)
            .OrderBy(r => r.Id)
            .ToList();
        foreach (var run in open)
        {
            run.Cancel(ctx.Time.GetUtcNow());
            subject.RaiseFrameworkEvent(new ScheduledRunCancelled(run.Id, run.Action, run.Purpose));
        }
    }

    private async Task<ScheduledRun?> FindOpenAsync(string type, string id, string purpose)
    {
        var key = ScheduledRun.KeyOf(type, id, purpose);
        await ctx.Db.ScheduledRuns.Where(r => r.OpenKey == key).LoadAsync(ctx.CancellationToken);
        return ctx.Db.ScheduledRuns.Local.FirstOrDefault(r => r.OpenKey == key && r.Id != ctx.ScheduledRunId);
    }

    private Task<SchedulePause?> FindPauseAsync(string type, string id)
        => ctx.Db.SchedulePauses.FindAsync([type, id], ctx.CancellationToken).AsTask();

    private (string Type, string Id) KeyOf(IAggregateRoot subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        var entry = ctx.Db.Entry(subject);
        return entry.State == EntityState.Detached
            ? throw new InvalidOperationException($"The {subject.GetType().Name} a run is about must be tracked: load it without AsNoTracking.")
            : (entry.Metadata.ClrType.Name, ChangeSetReader.KeyOf(entry));
    }

    private void CheckPlan(RunPlan plan)
    {
        if (!PurposePattern().IsMatch(plan.Purpose) || plan.Purpose.Length > ScheduledRun.NameMaxLength)
        {
            throw new InvalidOperationException($"The purpose of a run must match ^[a-z0-9-]+$, e.g. \"send-reminder\". Got \"{plan.Purpose}\".");
        }

        if (string.IsNullOrWhiteSpace(plan.Why) || plan.Why.Length > ScheduledRun.WhyMaxLength)
        {
            throw new InvalidOperationException($"A planned run needs a Why of 1 to {ScheduledRun.WhyMaxLength} characters.");
        }

        if (_catalog.FindGroup(plan.Group.Name) != plan.Group)
        {
            throw new InvalidOperationException($"The schedule group '{plan.Group.Name}' is not declared as a static readonly field.");
        }
    }

    private async Task ValidateAsync(SchedulableAction action, object input)
    {
        if (services.GetService(typeof(IValidator<>).MakeGenericType(input.GetType())) is not IValidator validator)
        {
            return;
        }

        var result = await validator.ValidateAsync(new ValidationContext<object>(input), ctx.CancellationToken);
        if (!result.IsValid)
        {
            // The field and code only: a message can repeat the value, and this text goes to the log.
            throw new InvalidOperationException(
                $"The input planned for '{action.Action.Name}' is not valid: {string.Join(", ", result.Errors.Select(e => $"{e.PropertyName} ({e.ErrorCode})"))}.");
        }
    }

    [GeneratedRegex(@"^[a-z0-9-]+\z")]
    private static partial Regex PurposePattern();
}
