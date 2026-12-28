using System.Text.Json;
using System.Text.Json.Nodes;
using AppTemplate.Api.Actions.Scheduling;
using AppTemplate.Domain.Common;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using OneOf;

namespace AppTemplate.Api.Actions;

/// <summary>
/// Runs a mutation from in-process code (imports, scheduled jobs, admin tasks): preview, then execute with the
/// returned token, on the same pipeline as HTTP and MCP. Validation, stale checks, telemetry and history all apply,
/// and the history rows record channel <c>in_process</c>. The run is the system's own: no user, every permission.
/// </summary>
/// <remarks>
/// The confirmation step is skipped by design: the calling code is the trusted decision-maker. Every state change
/// goes through an action (AGENTS.md golden rule 10), so in-process code uses this instead of changing aggregates or
/// calling <c>SaveChanges</c> itself. A <c>preview.stale</c> result is returned as is; the caller decides whether
/// to retry.
/// </remarks>
public sealed class ActionRunner(ActionRegistry registry, ActionPipeline pipeline, IOptions<JsonOptions> jsonOptions)
{
    /// <param name="action">The mutation name, e.g. <c>archive_project</c>.</param>
    /// <param name="input">An object serializing to the action's input record.</param>
    /// <param name="reason">Why the caller makes this change; stored in history. Optional.</param>
    /// <param name="cause">
    /// What set this change off: <see cref="Cause.Job"/> or <see cref="Cause.External"/>. Required outside an event
    /// handler. An event handler passes none: the outbox records the event that caused the change.
    /// </param>
    /// <param name="step">The process step this change belongs to, when there is one.</param>
    /// <returns>The execute response, or the first error from preview or execute.</returns>
    /// <exception cref="InvalidOperationException">No cause outside an event handler, or a cause inside one.</exception>
    public async Task<OneOf<ExecuteResponse, AppError>> RunAsync(
        string action, object input, string? reason, CancellationToken ct, Cause? cause = null, ProcessStep? step = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var caller = CallerOf(action, cause, step);
        if (registry.Find(action) is not { Kind: ActionKind.Mutation } descriptor)
        {
            return new RequestNotFound($"/api/actions/{action}");
        }

        var body = JsonSerializer.SerializeToNode(input, input.GetType(), jsonOptions.Value.SerializerOptions) as JsonObject ?? [];
        return await RunAsync(descriptor, body, reason, caller, ct);
    }

    /// <summary>
    /// Runs a planned action. The caller has entered the cause scope of the run. The save marks the run as done, also when
    /// the action changes nothing; when the run was changed since <paramref name="attempt"/> claimed it, nothing is saved.
    /// </summary>
    internal Task<OneOf<ExecuteResponse, AppError>> RunScheduledAsync(
        ActionDescriptor action, JsonObject input, string why, ScheduledAttempt attempt, CancellationToken ct)
        => RunAsync(action, input, why, CallerOf(action.Name, cause: null, step: null) with { ScheduledRun = attempt }, ct);

    private async Task<OneOf<ExecuteResponse, AppError>> RunAsync(
        ActionDescriptor descriptor, JsonObject body, string? reason, ActionCaller caller, CancellationToken ct)
    {
        var json = jsonOptions.Value.SerializerOptions;
        var preview = await pipeline.PreviewAsync(descriptor, JsonSerializer.SerializeToElement(body, json), caller, ct);
        if (preview.TryPickT1(out var error, out var previewed))
        {
            return error;
        }

        body["previewToken"] = previewed.PreviewToken;
        body[ActionPipeline.ReasonProperty] = reason;
        return await pipeline.ExecuteAsync(descriptor, JsonSerializer.SerializeToElement(body, json), caller, ct);
    }

    /// <summary>The in-process caller for one call, bound to the delivery it started in, if any.</summary>
    internal static ActionCaller CallerOf(string action, Cause? cause, ProcessStep? step)
    {
        var delivery = CauseScope.CurrentDelivery;
        return ActionCaller.InProcess(CauseOf(action, cause), step) with { Delivery = delivery };
    }

    /// <summary>
    /// Inside a delivery, the event the outbox is delivering; elsewhere, the cause the caller stated. Both mistakes are
    /// programming errors, so they throw before anything is previewed.
    /// </summary>
    private static Cause CauseOf(string action, Cause? stated) => (CauseScope.Current, stated) switch
    {
        ({ } delivered, null) => delivered,
        (null, { } own) => own,
        (null, null) => throw new InvalidOperationException(
            $"ActionRunner.RunAsync(\"{action}\") needs a cause outside an event handler: pass Cause.Job(\"<job-name>\") or Cause.External(\"<source>\", reference). An event handler passes none."),
        _ => throw new InvalidOperationException(
            $"ActionRunner.RunAsync(\"{action}\") was given a cause inside an event handler. Pass none: the outbox records the event that caused the change."),
    };
}
