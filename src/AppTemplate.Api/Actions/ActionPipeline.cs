using System.Diagnostics;
using System.Text.Json;
using AppTemplate.Api.Actions.Events;
using AppTemplate.Api.Actions.Outbox;
using AppTemplate.Api.Actions.Telemetry;
using AppTemplate.Api.Actions.Preview;
using AppTemplate.Api.Actions.Validation;
using AppTemplate.Api.Actions.Webhooks;
using AppTemplate.Api.Auth;
using AppTemplate.Api.Data;
using AppTemplate.Domain.Common;
using AppTemplate.Domain.Common.Rules;
using AppTemplate.Domain.Common.Scheduling;
using FluentValidation;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Options;
using OneOf;

namespace AppTemplate.Api.Actions;

/// <summary>
/// Runs preview, execute and query for every registered action (spec §7.4). HTTP and MCP are thin adapters over it.
/// </summary>
/// <remarks>
/// <para>
/// Each call opens its own DI scope, so it gets a fresh <see cref="AppDbContext"/> and fresh handler instance.
/// Every call first checks the caller (<c>auth.required</c>, <c>auth.forbidden</c>, <c>auth.insufficient_scope</c>), then
/// deserializes the body into the input record (<c>request.malformed</c> on failure) and runs the input's
/// <c>IValidator&lt;TInput&gt;</c> when one is registered (<c>validation.failed</c>).
/// </para>
/// <para>
/// Handler exceptions are not caught: they propagate to the host's exception handler, which answers
/// <c>internal.unexpected</c> without exception text.
/// </para>
/// </remarks>
public sealed partial class ActionPipeline(
    IServiceScopeFactory scopes,
    PreviewTokenSigner signer,
    TimeProvider time,
    IOptions<JsonOptions> jsonOptions,
    EventJson eventJson,
    ILogger<ActionPipeline> logger,
    ActionMetrics metrics,
    OutboxSubscriberRegistry subscribers,
    WebhookFanOut webhookFanOut,
    EventCatalog eventCatalog)
{
    /// <summary>Stale reasons reported in <c>details.reason</c> of <c>preview.stale</c>.</summary>
    public static class StaleReasons
    {
        public const string VersionChanged = "version_changed";
        public const string DomainError = "domain_error";
        public const string ChangesDiffer = "changes_differ";
        public const string ConcurrentWrite = "concurrent_write";
    }

    /// <summary>The optional execute envelope field stored on history rows. Reserved: no input record may declare it.</summary>
    public const string ReasonProperty = "reason";

    /// <summary>The execute envelope field that names the soft rules the caller overrides. Reserved like <see cref="ReasonProperty"/>.</summary>
    public const string AcknowledgedRulesProperty = "acknowledgedRules";

    public const string AcknowledgedRulesDescription =
        "The ids of the soft business rules the preview warned about (warnings[].rule.id), once the user accepts breaking them. Needs a reason. Omit when no warning has a rule.";

    private JsonSerializerOptions Json => jsonOptions.Value.SerializerOptions;

    /// <summary>
    /// Load, Summarize and Apply without saving; returns the change set and a signed token that binds it.
    /// Domain events are reported as side effects, then cleared; a preview never dispatches them.
    /// </summary>
    public Task<OneOf<PreviewResponse, AppError>> PreviewAsync(ActionDescriptor action, JsonElement body, ActionCaller caller, CancellationToken ct)
    {
        RequireKind(action, ActionKind.Mutation);
        ArgumentNullException.ThrowIfNull(caller);
        return InstrumentAsync(action, "preview", caller, activity => PreviewCoreAsync(action, body, caller, activity, ct));
    }

    private async Task<OneOf<PreviewResponse, AppError>> PreviewCoreAsync(
        ActionDescriptor action, JsonElement body, ActionCaller caller, Activity? activity, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();

        if ((await AuthorizeAsync(action, caller, db, ct)).TryPickT1(out var refused, out var user))
        {
            return refused;
        }

        var parsed = await ReadInputAsync(action, body, services, ct);
        if (parsed.TryPickT1(out var invalid, out var input))
        {
            return invalid;
        }

        var ctx = new ActionContext(db, time, replayIds: null, ct)
        {
            User = user, Access = await AccessOf(user, services, ct), Services = services, ScheduledRunId = caller.ScheduledRun?.RunId,
        };
        var handler = ActivatorUtilities.GetServiceOrCreateInstance(services, action.HandlerType);

        var loaded = await action.LoadAsync!(handler, input, ctx);
        if (FindForbiddenRecord(db, ctx.Access) is { } forbidden)
        {
            return forbidden;
        }

        if (loaded.Index != 0)
        {
            InspectRules(action, db, activity, loaded.Value);
            return (AppError)loaded.Value;
        }

        var target = loaded.Value;
        RequireTracked(action, db, target);
        TagAggregate(activity, db, target);
        var versions = AggregateVersions(db);
        var summary = action.Summarize!(handler, target, input);

        var applied = await action.ApplyAsync!(handler, target, input, ctx);
        if (FindForbiddenRecord(db, ctx.Access) is { } alsoForbidden)
        {
            return alsoForbidden;
        }

        InspectRules(action, db, activity, applied.Value);
        if (applied.Index != 0)
        {
            return (AppError)applied.Value;
        }

        await CancelRunsOfDeletedAsync(ctx);
        var (changes, events, _) = ReadChangeSet(action, ctx);
        var sideEffects = SideEffects(events, await LoadWebhooksAsync(db, events, ct));
        var warnings = Warnings(ctx, BrokenSoftRules(db));
        var expiresAt = time.GetUtcNow() + action.PreviewLifetime;
        var token = signer.Sign(new PreviewTokenPayload(
            action.Name,
            InputHasher.Hash(input, action.InputType, Json),
            versions,
            ChangeSetHasher.Hash(changes, sideEffects, warnings),
            [.. ctx.AllocatedIds],
            expiresAt,
            user?.Id.Value));

        // The scope is disposed without SaveChanges, so nothing is written.
        return new PreviewResponse(action.Name, summary, changes, sideEffects, warnings, token, expiresAt);
    }

    /// <summary>
    /// Re-runs the previewed action and commits it only if it still produces exactly the previewed change set.
    /// The body holds the input fields plus <c>previewToken</c>.
    /// </summary>
    /// <remarks>
    /// Order: caller, input, token signature, the token's user, action and input hash, expiry, Load (replaying
    /// allocated ids), record access, already-executed check, version check, Apply, record access again, change-set hash, version bump (only when something
    /// changed), history and outbox rows, save (skipped when nothing changed and no event was raised, except for a planned
    /// run, which the save marks as done), <c>ToResult</c>. History and outbox rows commit in
    /// the same SaveChanges as the aggregate; the outbox worker delivers the events to subscribers afterwards, at least
    /// once, so a subscriber failure never affects the execute's response.
    /// </remarks>
    /// <param name="caller">Who calls: checked first, and recorded on the history rows.</param>
    public Task<OneOf<ExecuteResponse, AppError>> ExecuteAsync(ActionDescriptor action, JsonElement body, ActionCaller caller, CancellationToken ct)
    {
        RequireKind(action, ActionKind.Mutation);
        ArgumentNullException.ThrowIfNull(caller);
        return InstrumentAsync(action, "execute", caller, activity => ExecuteCoreAsync(action, body, caller, activity, ct));
    }

    private async Task<OneOf<ExecuteResponse, AppError>> ExecuteCoreAsync(
        ActionDescriptor action, JsonElement body, ActionCaller caller, Activity? activity, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();

        if ((await AuthorizeAsync(action, caller, db, ct)).TryPickT1(out var refused, out var user))
        {
            return refused;
        }

        var parsed = await ReadInputAsync(action, body, services, ct);
        if (parsed.TryPickT1(out var invalid, out var input))
        {
            return invalid;
        }

        if (ReadReason(body).TryPickT1(out var badReason, out var reason))
        {
            return badReason;
        }

        if (ReadAcknowledgedRules(body).TryPickT1(out var badRules, out var acknowledged))
        {
            return badRules;
        }

        var tokenText = body.TryGetProperty("previewToken", out var tokenElement) && tokenElement.ValueKind == JsonValueKind.String
            ? tokenElement.GetString()
            : null;
        if (string.IsNullOrEmpty(tokenText) || signer.Verify(tokenText).TryPickT1(out _, out var token))
        {
            return new PreviewTokenInvalid();
        }

        if (token.UserId != user?.Id.Value)
        {
            return PreviewTokenMismatch.OtherUser();
        }

        if (!string.Equals(token.Action, action.Name, StringComparison.Ordinal))
        {
            return new PreviewTokenMismatch(token.Action, action.Name);
        }

        if (!string.Equals(token.InputHash, InputHasher.Hash(input, action.InputType, Json), StringComparison.Ordinal))
        {
            return new PreviewTokenMismatch($"{action.Name} with the previewed input", $"{action.Name} with different input");
        }

        if (time.GetUtcNow() >= token.ExpiresAt)
        {
            return new PreviewExpired(token.ExpiresAt);
        }

        var ctx = new ActionContext(db, time, token.AllocatedIds, ct)
        {
            User = user, Access = await AccessOf(user, services, ct), Services = services, ScheduledRunId = caller.ScheduledRun?.RunId,
        };
        var handler = ActivatorUtilities.GetServiceOrCreateInstance(services, action.HandlerType);

        var loaded = await action.LoadAsync!(handler, input, ctx);
        if (FindForbiddenRecord(db, ctx.Access) is { } forbidden)
        {
            return forbidden;
        }

        if (loaded.Index == 0)
        {
            RequireTracked(action, db, loaded.Value);
            TagAggregate(activity, db, loaded.Value);
        }

        if (await AnyCreatedAggregateExistsAsync(db, ct))
        {
            return new PreviewAlreadyExecuted(action.Name);
        }

        if (loaded.Index != 0)
        {
            InspectRules(action, db, activity, loaded.Value);
            return Stale(action, StaleReasons.DomainError, CauseOf((AppError)loaded.Value));
        }

        var target = loaded.Value;
        if (!AggregateVersions(db).SequenceEqual(token.AggregateVersions))
        {
            return Stale(action, StaleReasons.VersionChanged, cause: null);
        }

        var applied = await action.ApplyAsync!(handler, target, input, ctx);
        if (FindForbiddenRecord(db, ctx.Access) is { } alsoForbidden)
        {
            return alsoForbidden;
        }

        InspectRules(action, db, activity, applied.Value);
        if (applied.Index != 0)
        {
            return Stale(action, StaleReasons.DomainError, CauseOf((AppError)applied.Value));
        }

        await CancelRunsOfDeletedAsync(ctx);

        // The hash ignores subscribers, so webhooks are loaded only once the change set is known to match.
        var (changes, events, changedRoots) = ReadChangeSet(action, ctx);
        var softRules = BrokenSoftRules(db);
        if (!string.Equals(ChangeSetHasher.Hash(changes, SideEffects(events, webhooks: []), Warnings(ctx, softRules)), token.ChangesHash, StringComparison.Ordinal))
        {
            return Stale(action, StaleReasons.ChangesDiffer, cause: null);
        }

        // After the hash check, so nobody acknowledges a rule the preview did not show.
        var inProcess = caller.Channel == ActionCaller.InProcessChannel;
        if (softRules.Count > 0 && (inProcess || reason is null || softRules.Any(f => !acknowledged.Contains(f.Rule.Id))))
        {
            TagRules(activity, softRules);
            return new RuleAcknowledgementRequired(softRules, inProcess);
        }

        // Every aggregate the execute changed gets a new Version, so its concurrency token guards the save and other
        // open previews of it go stale. An unchanged aggregate keeps its Version, so its other open previews stay valid.
        foreach (var root in changedRoots)
        {
            root.IncrementVersion();
        }

        // A rule subject or a dependency the execute did not change keeps its Version, but the save still checks it:
        // rewriting the same Version makes EF guard the row with its concurrency token, so a write to the subject after
        // the check gives preview.stale (concurrent_write) instead of committing a decision made on old facts.
        foreach (var subject in db.ChangeTracker.Entries<IAggregateRoot>()
            .Where(e => e.State == EntityState.Unchanged && (e.Entity.RuleFindings.Count > 0 || ctx.Dependencies.Contains(e.Entity))))
        {
            subject.Property(nameof(IAggregateRoot.Version)).IsModified = true;
        }

        List<HistoryEntry> historyRows = [];
        var occurredAt = time.GetUtcNow();

        // Like Version, the commit stamp is set after the change set is hashed, so a preview and its execute match
        // although the clock moved between them. It is the same moment the history rows record.
        foreach (var stamped in db.ChangeTracker.Entries<ICommitStamped>().Where(e => e.State == EntityState.Added))
        {
            stamped.Entity.StampCommit(occurredAt);
        }

        // A planned run is done in the save of its own effect, so there is no moment with one and not the other. State and
        // Attempts are concurrency tokens: a run that is cancelled, moved or taken over before the save stops it.
        var executionId = Guid.CreateVersion7();
        ScheduledRun? run = null;
        if (caller.ScheduledRun is { } claim)
        {
            run = await db.ScheduledRuns.FirstOrDefaultAsync(r => r.Id == claim.RunId, ct);
            if (run is not { State: RunState.Planned } || run.Attempts != claim.Attempt)
            {
                return Stale(action, StaleReasons.ConcurrentWrite, cause: null);
            }

            run.Complete(occurredAt, executionId);
        }

        // History rows are added after the change set is read and hashed, so they never appear in a response,
        // and they commit in the same SaveChanges as the aggregate.
        var changed = changes.Count > 0 || events.Count > 0;
        if (changed)
        {
            var correlationId = await CorrelationOfAsync(db, caller.Cause, executionId, ct);
            historyRows = HistoryRows(db, action, events, caller, run, reason, occurredAt, executionId, correlationId).ToList();
            db.History.AddRange(historyRows);
            LinkPlannedRuns(db, events, historyRows);
            db.RuleOverrides.AddRange(softRules.Select(f => new RuleOverride(executionId, f.Rule.Id, f.Statement, f.Message, occurredAt)));

            // Which setting values this change read: settings history alone cannot say that afterwards.
            db.SettingUses.AddRange(ctx.SettingsUsed.Select(v => new SettingUse(executionId, v, occurredAt)));

            // One outbox row per event and subscriber, committed with the change; the outbox worker delivers them.
            db.OutboxDeliveries.AddRange(DeliveryRows(events, historyRows, await LoadWebhooksAsync(db, events, ct)));
        }

        if (changed || run is not null)
        {
            // Checked last, after every await: a call a handler left running must not save under an event it outlived.
            if (caller.Delivery is { HasEnded: true })
            {
                throw new InvalidOperationException(
                    $"\"{action.Name}\" ran on after the event delivery that started it ended. A handler must await every ActionRunner call it makes.");
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Stale(action, StaleReasons.ConcurrentWrite, cause: null);
            }
            catch (DbUpdateException e)
            {
                // Two executes of one create token racing past the check above: the loser hits the key constraint.
                if (await AnyCreatedAggregateExistsAsync(db, ct))
                {
                    return new PreviewAlreadyExecuted(action.Name);
                }

                // Another execute took a unique value, such as a login or a name, after Load looked for it. A new
                // preview finds that value and answers with the domain error.
                if (UniqueViolation.Is(e))
                {
                    return Stale(action, StaleReasons.ConcurrentWrite, cause: null);
                }

                throw;
            }
        }

        // From the history rows, because the change stream makes its hints from them too: the ids and versions match.
        var aggregates = historyRows.Select(r => new ChangedAggregate(r.AggregateType, r.AggregateId, r.AggregateVersion)).Distinct().ToList();
        return new ExecuteResponse(action.Name, action.ToResult!(handler, target), changes, aggregates);
    }

    /// <summary>Runs a query in its own scope and returns its output.</summary>
    public Task<OneOf<object, AppError>> QueryAsync(ActionDescriptor action, JsonElement body, ActionCaller caller, CancellationToken ct)
    {
        RequireKind(action, ActionKind.Query);
        ArgumentNullException.ThrowIfNull(caller);
        return InstrumentAsync(action, "query", caller, _ => QueryCoreAsync(action, body, caller, ct));
    }

    private async Task<OneOf<object, AppError>> QueryCoreAsync(ActionDescriptor action, JsonElement body, ActionCaller caller, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();

        if ((await AuthorizeAsync(action, caller, db, ct)).TryPickT1(out var refused, out var user))
        {
            return refused;
        }

        var parsed = await ReadInputAsync(action, body, services, ct);
        if (parsed.TryPickT1(out var invalid, out var input))
        {
            return invalid;
        }

        var ctx = new ActionContext(db, time, replayIds: null, ct) { User = user, Access = await AccessOf(user, services, ct), Services = services };
        var handler = ActivatorUtilities.GetServiceOrCreateInstance(services, action.HandlerType);
        var result = await action.RunAsync!(handler, input, ctx);
        return result.Index == 0 ? OneOf<object, AppError>.FromT0(result.Value) : (AppError)result.Value;
    }

    /// <summary>
    /// The answer to a call whose body is not JSON: the caller is checked first, as on every call, so
    /// <paramref name="malformed"/> is returned only to a caller who may call the action.
    /// </summary>
    public async Task<AppError> RejectUnreadableAsync(
        ActionDescriptor action, string phase, ActionCaller caller, RequestMalformed malformed, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(malformed);
        var result = await InstrumentAsync<object>(action, phase, caller, async _ =>
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            return (await AuthorizeAsync(action, caller, db, ct)).TryPickT1(out var refused, out var _) ? refused : malformed;
        });
        return result.AsT1;
    }

    /// <summary>
    /// Runs before the input is read, so a refused caller learns nothing from validation messages. The result is the
    /// calling user, or null for the system.
    /// </summary>
    private static async Task<OneOf<CurrentUser?, AppError>> AuthorizeAsync(
        ActionDescriptor action, ActionCaller caller, AppDbContext db, CancellationToken ct)
    {
        if (caller.IsSystem)
        {
            return (CurrentUser?)null;
        }

        if (action.PeopleOnly && (caller.Channel == ActionCaller.McpChannel || caller.User?.AgentConnectionId is not null))
        {
            return new AuthPeopleOnly(action.Name);
        }

        if (caller.User is null || await CallerAuthorization.LoadAsync(db, caller.User, ct) is not { } user)
        {
            return new AuthRequired();
        }

        return CallerAuthorization.Check(action, user) is { } refused ? refused : user;
    }

    private static async Task<RecordAccess> AccessOf(CurrentUser? user, IServiceProvider services, CancellationToken ct)
        => user is null ? RecordAccess.System : await services.GetRequiredService<RecordAccessLoader>().ForAsync(user, ct);

    /// <summary>
    /// The first loaded record that is in none of the caller's access groups. Checked after <c>Load</c> and again after
    /// <c>Apply</c>, which can load more, and before anything else looks at the outcome: an error or a business rule
    /// would tell the caller about the record. The groups are those the record had before this change, so a user may
    /// move a record out of their own group, or unshare it from them.
    /// </summary>
    private static AuthRecordForbidden? FindForbiddenRecord(AppDbContext db, RecordAccess access)
    {
        if (access.Groups is null)
        {
            return null;
        }

        foreach (var entry in db.ChangeTracker.Entries<IAccessGrouped>().Where(e => e.State != EntityState.Added))
        {
            if (!access.CanSeeAny(entry.Property(e => e.AccessGroups).OriginalValue))
            {
                return new AuthRecordForbidden(entry.Metadata.ClrType.Name, ChangeSetReader.KeyOf(entry));
            }
        }

        return null;
    }

    private async Task<OneOf<object, AppError>> ReadInputAsync(
        ActionDescriptor action, JsonElement body, IServiceProvider services, CancellationToken ct)
    {
        if (body.ValueKind != JsonValueKind.Object)
        {
            return new RequestMalformed($"The request body must be a JSON object holding the input of '{action.Name}'.", "$");
        }

        if (MissingRequiredField(action.InputType, body) is { } missing)
        {
            return new RequestMalformed($"The request body is missing the required field '{missing}' of '{action.Name}'.", $"$.{missing}");
        }

        object? input;
        try
        {
            input = body.Deserialize(action.InputType, Json);
        }
        catch (JsonException e)
        {
            var path = e.Path ?? "$";
            return new RequestMalformed($"The request body does not match the input of '{action.Name}' at '{path}'.", path);
        }

        if (input is null)
        {
            return new RequestMalformed($"The request body must be a JSON object holding the input of '{action.Name}'.", "$");
        }

        if (services.GetService(typeof(IValidator<>).MakeGenericType(action.InputType)) is IValidator validator)
        {
            var result = await validator.ValidateAsync(new ValidationContext<object>(input), ct);
            if (!result.IsValid)
            {
                return ValidationFailedMapper.From(result);
            }
        }

        return input;
    }

    /// <summary>
    /// The JSON name of the first required input field absent from <paramref name="body"/>, or null. Required means
    /// <c>required</c>/<c>[JsonRequired]</c>, or a constructor parameter without a default value (the serializer
    /// enforces the same with <c>RespectRequiredConstructorParameters</c>, but reports only <c>$</c> as the path).
    /// </summary>
    private string? MissingRequiredField(Type inputType, JsonElement body)
    {
        var comparison = Json.PropertyNameCaseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var property in Json.GetTypeInfo(inputType).Properties)
        {
            var required = property.IsRequired || property.AssociatedParameter is { HasDefaultValue: false, IsMemberInitializer: false };
            if (required && !body.EnumerateObject().Any(p => string.Equals(p.Name, property.Name, comparison)))
            {
                return property.Name;
            }
        }

        return null;
    }

    /// <summary>(type, id, Version) of every tracked aggregate root that already exists in the database, sorted.</summary>
    private static List<AggregateVersion> AggregateVersions(AppDbContext db)
        => [.. db.ChangeTracker.Entries<IAggregateRoot>()
            .Where(e => e.State is EntityState.Unchanged or EntityState.Modified)
            .Select(e => new AggregateVersion(e.Metadata.ClrType.Name, ChangeSetReader.KeyOf(e), e.Entity.Version))
            .OrderBy(v => v.Type, StringComparer.Ordinal)
            .ThenBy(v => v.Id, StringComparer.Ordinal)];

    /// <summary>True when an aggregate the handler added (with a replayed id) is already in the database.</summary>
    private static async Task<bool> AnyCreatedAggregateExistsAsync(AppDbContext db, CancellationToken ct)
    {
        foreach (var entry in db.ChangeTracker.Entries<IAggregateRoot>().Where(e => e.State == EntityState.Added).ToList())
        {
            if (await entry.GetDatabaseValuesAsync(ct) is not null)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Pending changes, the raised domain events with their owning root (then cleared on it), and
    /// every aggregate root that owns at least one change: these are the roots whose <c>Version</c> the execute bumps.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// An event has no <c>[Event]</c>, an aggregate changed without raising an event of its own or despite a broken hard
    /// rule, or a change has no tracked owning root. All are programming errors: history must be a complete record, so the call fails as
    /// <c>internal.unexpected</c> and nothing commits.
    /// </exception>
    private static (IReadOnlyList<Change> Changes, IReadOnlyList<RaisedEvent> Events, IReadOnlyList<IAggregateRoot> ChangedRoots)
        ReadChangeSet(ActionDescriptor action, ActionContext ctx)
    {
        var db = ctx.Db;
        var changes = ChangeSetReader.Read(db.ChangeTracker, ctx.Withheld, ctx.ShownWhenSaved);
        var changedRoots = ChangedRoots(action, db);
        var roots = db.ChangeTracker.Entries<IAggregateRoot>().ToList();
        List<RaisedEvent> events = [.. roots.SelectMany(root => root.Entity.DomainEvents.Select(e =>
            new RaisedEvent(e, root.Entity, root.Metadata.ClrType.Name, ChangeSetReader.KeyOf(root))))];
        foreach (var root in roots)
        {
            root.Entity.ClearDomainEvents();
        }

        foreach (var raised in events)
        {
            EventNames.Of(raised.Event.GetType());
        }

        foreach (var root in changedRoots.Where(r => !events.Any(e => ReferenceEquals(e.Root, r.Entity))))
        {
            throw new InvalidOperationException(
                $"Action '{action.Name}' changed {root.Metadata.ClrType.Name} {ChangeSetReader.KeyOf(root)} without raising a domain event "
                + "on that aggregate. Every method that changes state must raise an event so the change is recorded in history.");
        }

        // Raising an event is an effect too (history, outbox), even when no stored value changed.
        var affectedRoots = roots.Where(r => changedRoots.Any(c => ReferenceEquals(c.Entity, r.Entity))
            || events.Any(e => ReferenceEquals(e.Root, r.Entity)));
        foreach (var root in affectedRoots.Where(r => r.Entity.RuleFindings.Any(f => f is { IsBroken: true, Rule: HardRule })))
        {
            throw new InvalidOperationException(
                $"Action '{action.Name}' changed {root.Metadata.ClrType.Name} {ChangeSetReader.KeyOf(root)} although it broke a hard business rule. "
                + "The aggregate method must return what Enforce returns before it changes state.");
        }

        return (changes, events, [.. changedRoots.Select(r => r.Entity)]);
    }

    /// <summary>A record that is deleted takes its open runs and its pause with it, so none is left without a subject.</summary>
    private static async Task CancelRunsOfDeletedAsync(ActionContext ctx)
    {
        foreach (var root in ctx.Db.ChangeTracker.Entries<IAggregateRoot>().Where(e => e.State == EntityState.Deleted).ToList())
        {
            await ctx.Planner.ForgetAsync(root.Entity);
        }
    }

    /// <summary>The row of the event that planned or moved a run is the cause of what the run does. The rows pair with the events by index.</summary>
    private static void LinkPlannedRuns(AppDbContext db, IReadOnlyList<RaisedEvent> events, IReadOnlyList<HistoryEntry> historyRows)
    {
        for (var i = 0; i < events.Count; i++)
        {
            if (events[i].Event is IPlansRun { RunId: var id })
            {
                db.ScheduledRuns.Local.First(r => r.Id == id).SetPlannedBy(historyRows[i]);
            }
        }
    }

    private IReadOnlyList<SideEffect> SideEffects(IReadOnlyList<RaisedEvent> events, IReadOnlyList<WebhookTarget> webhooks)
        => [.. events.Select(r => ToSideEffect(r.Event, webhooks))];

    private SideEffect ToSideEffect(IDomainEvent raised, IReadOnlyList<WebhookTarget> webhooks)
    {
        var type = raised.GetType();
        return new SideEffect(
            type.Name, EventNames.Of(type).Name, JsonSerializer.SerializeToNode(raised, type, eventJson.Options)!, [.. KeysFor(type, webhooks)]);
    }

    /// <summary>The active webhooks, queried only when there is an event to deliver.</summary>
    private async Task<IReadOnlyList<WebhookTarget>> LoadWebhooksAsync(AppDbContext db, IReadOnlyList<RaisedEvent> events, CancellationToken ct)
        => events.Count == 0 ? [] : await webhookFanOut.LoadAsync(db, ct);

    /// <summary>
    /// Every subscriber an event fans out to. The preview and the delivery rows both use it, so they agree. Webhooks get
    /// only events in the catalog, because delivery refuses any other.
    /// </summary>
    private IEnumerable<string> KeysFor(Type eventType, IReadOnlyList<WebhookTarget> webhooks)
    {
        var name = EventNames.Of(eventType).Name;
        var matching = eventCatalog.Names.Contains(name) ? webhooks.Where(w => w.Filter.Matches(eventType, name)) : [];
        return [.. subscribers.KeysFor(eventType), .. matching.Select(w => w.Key)];
    }

    /// <summary>The distinct tracked roots owning the pending changes, in tracker order.</summary>
    private static List<EntityEntry<IAggregateRoot>> ChangedRoots(ActionDescriptor action, AppDbContext db)
    {
        List<EntityEntry<IAggregateRoot>> roots = [];
        foreach (var entry in ChangeSetReader.ChangedEntries(db.ChangeTracker))
        {
            var root = ChangeSetReader.RootOf(entry) ?? throw new InvalidOperationException(
                $"Action '{action.Name}' changed {entry.Metadata.ClrType.Name} {ChangeSetReader.KeyOf(entry)}, which no tracked aggregate root owns. "
                + "Load the owning aggregate and change the entity through it.");
            if (!roots.Any(r => ReferenceEquals(r.Entity, root.Entity)))
            {
                roots.Add(root.Context.Entry((IAggregateRoot)root.Entity));
            }
        }

        return roots;
    }

    /// <summary>One delivery row per (event, subscriber); <paramref name="historyRows"/> pairs with <paramref name="events"/> by index.</summary>
    private IEnumerable<OutboxDelivery> DeliveryRows(
        IReadOnlyList<RaisedEvent> events, IReadOnlyList<HistoryEntry> historyRows, IReadOnlyList<WebhookTarget> webhooks)
    {
        var now = time.GetUtcNow();
        for (var i = 0; i < events.Count; i++)
        {
            foreach (var key in KeysFor(events[i].Event.GetType(), webhooks))
            {
                yield return new OutboxDelivery(historyRows[i], key, now);
            }
        }
    }

    /// <summary>
    /// The chain this execute joins: its parent's, or the parent's execution when the parent is from before causes were
    /// recorded, or a new chain that this execute starts. A parent that does not exist is a programming error.
    /// </summary>
    private static async Task<Guid> CorrelationOfAsync(AppDbContext db, Cause cause, Guid executionId, CancellationToken ct)
    {
        if (cause.CausationId is not { } parentId)
        {
            return executionId;
        }

        var parent = await db.History.AsNoTracking()
            .Where(h => h.Id == parentId)
            .Select(h => new { h.CorrelationId, h.ExecutionId })
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"The history row {parentId} that caused this change does not exist.");
        return parent.CorrelationId ?? parent.ExecutionId;
    }

    /// <summary>One history row per raised event, all sharing the execute's time, execution id and cause.</summary>
    /// <param name="run">
    /// The planned run this call executes. Its reason was written for people who may see its subject, so only the rows of
    /// that record get it.
    /// </param>
    private IEnumerable<HistoryEntry> HistoryRows(
        AppDbContext db, ActionDescriptor action, IReadOnlyList<RaisedEvent> events, ActionCaller caller, ScheduledRun? run, string? reason,
        DateTimeOffset occurredAt, Guid executionId, Guid correlationId)
    {
        var traceId = Activity.Current?.TraceId.ToString();
        foreach (var raised in events)
        {
            var name = EventNames.Of(raised.Event.GetType());
            var showsReason = run is null || (run.SubjectType == raised.AggregateType && run.SubjectId == raised.AggregateId);
            var (groups, previousGroups) = AccessGroupsOf(db, raised.Root);
            yield return new HistoryEntry(
                raised.AggregateType,
                raised.AggregateId,
                raised.Root.Version,
                name.Name,
                name.Version,
                JsonSerializer.Serialize(raised.Event, raised.Event.GetType(), eventJson.Options),
                occurredAt,
                executionId,
                action.Name,
                caller.Channel,
                caller.Client,
                caller.User?.UserId.Value,
                showsReason ? reason : null,
                traceId,
                groups,
                previousGroups)
            {
                AgentConnectionId = caller.User?.AgentConnectionId?.Value,
                CorrelationId = correlationId,
                CausationId = caller.Cause.CausationId,
                CauseKind = caller.Cause.Kind,
                CauseName = caller.Cause.Name,
                CauseReference = caller.Cause.Reference,
                CauseDueAt = caller.Cause.DueAt,
                Step = caller.Step is { } step ? JsonSerializer.Serialize(step, Json) : null,
            };
        }
    }

    /// <summary>
    /// The root's access groups, and those it had before when this execute changes them, as <see cref="AccessGroupList"/>
    /// writes them.
    /// </summary>
    private static (string? Groups, string? Previous) AccessGroupsOf(AppDbContext db, IAggregateRoot root)
    {
        if (root is not IAccessGrouped grouped)
        {
            return (null, null);
        }

        var entry = db.Entry(grouped);
        var groups = entry.Property(e => e.AccessGroups);
        var now = AccessGroupList.Format(groups.CurrentValue);
        var before = entry.State == EntityState.Added ? now : AccessGroupList.Format(groups.OriginalValue);
        return (now, before == now ? null : before);
    }

    /// <summary>
    /// The optional <c>reason</c> envelope field: trimmed, with empty, whitespace, JSON null and absent all meaning none.
    /// Not part of the input or the preview token, so any reason may accompany a confirmed preview.
    /// </summary>
    private static OneOf<string?, AppError> ReadReason(JsonElement body)
    {
        if (!body.TryGetProperty(ReasonProperty, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return (string?)null;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            return new RequestMalformed("The optional 'reason' must be a string.", "$.reason");
        }

        var reason = element.GetString()!.Trim();
        if (reason.Length > HistoryEntry.ReasonMaxLength)
        {
            return new RequestMalformed(
                $"The 'reason' is {reason.Length} characters; shorten it to at most {HistoryEntry.ReasonMaxLength}.", "$.reason");
        }

        return reason.Length == 0 ? null : reason;
    }

    /// <summary>The optional <c>acknowledgedRules</c> envelope field; absent and JSON null mean none. Ids of rules that are not broken are ignored.</summary>
    private static OneOf<HashSet<string>, AppError> ReadAcknowledgedRules(JsonElement body)
    {
        if (!body.TryGetProperty(AcknowledgedRulesProperty, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return new HashSet<string>();
        }

        if (element.ValueKind != JsonValueKind.Array || element.EnumerateArray().Any(e => e.ValueKind != JsonValueKind.String))
        {
            return new RequestMalformed($"The optional '{AcknowledgedRulesProperty}' must be a list of rule ids.", $"$.{AcknowledgedRulesProperty}");
        }

        return element.EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>A domain event together with the tracked root that raised it.</summary>
    private sealed record RaisedEvent(IDomainEvent Event, IAggregateRoot Root, string AggregateType, string AggregateId);

    /// <summary>
    /// Wraps one phase in its span, records metrics once, and logs an <see cref="AppError"/> result once at the boundary.
    /// Unhandled exceptions are tagged <c>internal.unexpected</c> and rethrown; the host's exception handlers log them.
    /// </summary>
    private async Task<OneOf<T, AppError>> InstrumentAsync<T>(
        ActionDescriptor action, string phase, ActionCaller caller, Func<Activity?, Task<OneOf<T, AppError>>> run)
    {
        using var activity = ActionTelemetry.Source.StartActivity($"action {action.Name} {phase}");
        activity?.SetTag(ActionTelemetry.TagName, action.Name);
        activity?.SetTag(ActionTelemetry.TagPhase, phase);
        activity?.SetTag(ActionTelemetry.TagUserId, caller.User?.UserId.Value.ToString());
        activity?.SetTag(ActionTelemetry.TagAgentId, caller.User?.AgentConnectionId?.Value.ToString());
        var started = Stopwatch.GetTimestamp();
        var outcome = ActionTelemetry.OutcomeUnexpected;
        try
        {
            var result = await run(activity);
            if (result.TryPickT1(out var error, out _))
            {
                outcome = error.Code;
                if (error is PreviewStale stale)
                {
                    activity?.SetTag(ActionTelemetry.TagStaleReason, stale.Reason);
                }

                ActionLog.ActionFailed(logger, action.Name, phase, error.Code, (activity ?? Activity.Current)?.TraceId.ToString() ?? "");
            }
            else
            {
                outcome = ActionTelemetry.OutcomeSuccess;
            }

            return result;
        }
        catch
        {
            activity?.SetStatus(ActivityStatusCode.Error);
            throw;
        }
        finally
        {
            activity?.SetTag(ActionTelemetry.TagOutcome, outcome);
            metrics.Record(action.Name, phase, outcome, Stopwatch.GetElapsedTime(started));
        }
    }

    /// <summary>
    /// The change set is read from the change tracker, so an untracked aggregate (loaded with <c>AsNoTracking</c>)
    /// would preview no changes and execute as a silent no-op. Fail loudly instead: the exception surfaces as
    /// <c>internal.unexpected</c> and is logged with the handler type.
    /// </summary>
    private static void RequireTracked(ActionDescriptor action, AppDbContext db, object target)
    {
        if (db.Entry(target).State == EntityState.Detached)
        {
            throw new InvalidOperationException(
                $"{action.HandlerType.FullName}.Load returned an untracked {target.GetType().Name} for '{action.Name}'. "
                + "Load must return a tracked aggregate (no AsNoTracking): query it from ctx.Db with tracking, or ctx.Db.Add a new one.");
        }
    }

    private static void TagAggregate(Activity? activity, AppDbContext db, object target)
    {
        if (activity is null)
        {
            return;
        }

        var entry = db.Entry(target);
        activity.SetTag(ActionTelemetry.TagAggregateType, entry.Metadata.ClrType.Name);
        activity.SetTag(ActionTelemetry.TagAggregateId, ChangeSetReader.KeyOf(entry));
    }

    /// <summary>
    /// Checks that the action declares every business rule its aggregates enforced, broken or not, and tags the span
    /// with the rules that blocked the call.
    /// </summary>
    /// <param name="outcome">The value <c>Load</c> or <c>Apply</c> returned.</param>
    /// <exception cref="InvalidOperationException">
    /// An enforced rule is missing from <see cref="IGuardedByRules.Rules"/>. A programming error: the catalogue and the
    /// coverage tests would not know that the rule guards this action. Or a finding lacks the value of a setting its
    /// rule reads, so its statement cannot be shown.
    /// </exception>
    private static void InspectRules(ActionDescriptor action, AppDbContext db, Activity? activity, object outcome)
    {
        var blocked = (outcome as RuleBlocked)?.Findings ?? [];
        var findings = db.ChangeTracker.Entries<IAggregateRoot>().SelectMany(e => e.Entity.RuleFindings).Concat(blocked).ToList();
        foreach (var finding in findings)
        {
            // Throws when a setting the rule reads has no value in the finding.
            _ = finding.Statement;
        }

        var undeclared = findings.Select(f => f.Rule).Distinct().Except(action.Rules).Select(r => r.Id).ToList();
        if (undeclared.Count > 0)
        {
            throw new InvalidOperationException(
                $"Action '{action.Name}' enforced business rules it does not declare: {string.Join(", ", undeclared)}. "
                + $"List them in {action.HandlerType.Name}.{nameof(IGuardedByRules.Rules)}.");
        }

        if (blocked.Count > 0)
        {
            TagRules(activity, blocked);
        }
    }

    private static void TagRules(Activity? activity, IReadOnlyList<RuleFinding> findings)
        => activity?.SetTag(ActionTelemetry.TagRuleId, string.Join(',', findings.Select(f => f.Rule.Id).Distinct(StringComparer.Ordinal)));

    /// <summary>The soft rules the tracked aggregates found broken, in the order they were enforced.</summary>
    private static List<RuleFinding> BrokenSoftRules(AppDbContext db)
        => [.. db.ChangeTracker.Entries<IAggregateRoot>().SelectMany(e => e.Entity.RuleFindings).Where(f => f is { IsBroken: true, Rule: SoftRule })];

    /// <summary>The handler's notes, then one warning per broken soft rule. The token binds them, so execute sees the same rules.</summary>
    private static IReadOnlyList<PreviewWarning> Warnings(ActionContext ctx, IReadOnlyList<RuleFinding> softRules)
        => [.. ctx.Warnings, .. softRules.Select(f => new PreviewWarning(f.Rule.Id, f.Message, BrokenRule.From(f)))];

    private static object CauseOf(AppError error) => new { code = error.Code, message = error.Message, details = error.Details };

    private PreviewStale Stale(ActionDescriptor action, string reason, object? cause)
    {
        LogStale(logger, action.Name, reason);
        return new PreviewStale(action.Name, reason, cause);
    }

    private static void RequireKind(ActionDescriptor action, ActionKind kind)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (action.Kind != kind)
        {
            throw new ArgumentException($"'{action.Name}' is a {action.Kind}, not a {kind}.", nameof(action));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Execute of {Action} rejected: preview is stale ({Reason})")]
    private static partial void LogStale(ILogger logger, string action, string reason);
}
