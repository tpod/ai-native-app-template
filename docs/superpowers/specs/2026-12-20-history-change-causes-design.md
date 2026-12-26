# History that stores the cause of every change: design

Date: 2026-12-20. Status: **approved** on 2026-12-25 and checked against main at `4a13442`, after access groups, `list_activity`, the people-first history UI and runtime settings had landed. The next step is `superpowers:writing-plans`.

## Context

In an app with long-running processes, handlers, timers, people and agents change the same record over months. Whoever opens it must see what happened and **why**, and an agent must get the same information as a person.

Today a handler that calls `ActionRunner` leaves a row saying only that the system did it. `OutboxProcessor` knows which event it was handling and drops that. A cause cannot be rebuilt later, so it must be stored before apps have real data.

## Decisions by the user (2026-12-20)

- **Approach C:** two ids plus one typed trigger. Grounds (inputs, rules, options not taken) go in event payloads.
- **No claimed cause from HTTP or MCP callers.** They use `reason`. A call by a person or agent always starts a new chain.

Points marked **(my call)** were not discussed. Check those while reading.

## Goals

- Every new row says what set the change off and which chain it belongs to.
- Handlers get this without any code. Other in-process code cannot forget it.
- A reader can follow a chain backwards and forwards, across aggregates.
- Facts recorded by the framework, statements by app code and claims by callers are told apart, for people and agents.

## Non-goals

- Records of decisions or rule checks. An app raises an event with them, for example `ticket.escalated { rule, waitedHours, limitHours }`. "Waited" or "branch not taken" also needs an event, because history stores changes only.
- Several causes for one change, such as a step that waits for two events. The event that completed the wait is the cause.
- The scheduler, the settings system, a workflow engine, loop detection.
- Filling in causes for existing rows.

## Anti-goals

- **A cause that changes what a call may do.** It never reaches the permission check.
- **A guess shown as a fact.**
- **A leak** of a record the reader may not see.

## Approaches considered

- **A. Ids in `reason`.** No schema change, but easy to forget and mixes facts with claims.
- **B. Correlation and causation ids only**, as in Axon, NServiceBus and the CloudEvents correlation extension. Cannot express a job, a deadline or an outside message.
- **C. B plus a typed trigger.** Chosen. Temporal does the same with its `initiator`.
- **D. C plus evidence tables**, closest to W3C PROV and Camunda's decision history. More tables and API before any app has used it. Can be added on top of C.

## Design

### 1. New columns on `History`

All are nullable and the same for every row of one execute. Null `CauseKind` means "not recorded" (old rows).

| Column | Meaning |
|---|---|
| `CorrelationId` (Guid) | The chain: the `ExecutionId` of the execute that started it |
| `CausationId` (long) | The history row that directly led to this change. Null at the start of a chain |
| `CauseKind` (string, 20) | `request`, `event`, `job` or `external` |
| `CauseName` (string, 200) | `event`: the subscriber key. `job`: its name. `external`: the source |
| `CauseReference` (string, 200) | `external`: the sender's own reference. `job`: an optional run id |
| `Step` (JSON) | Optional process step: `process`, `version`, `step`, `instance` |

- `CorrelationId` = the parent's `CorrelationId`, or the parent's `ExecutionId` if the parent is an old row, or the row's own `ExecutionId` without a parent.
- The pipeline reads the parent row once per in-process execute that has one. A missing parent is a programming error: `internal.unexpected`, nothing saved.
- `CausationId` points to history, never to the outbox, whose rows are deleted after 7 days.
- Indexes on `CorrelationId` and `ExecutionId`. One migration, `AddHistoryCause`, for both providers, with no backfill.

**A workflow step is not a trigger (change from the comparison, my call).** A step runs *because* an event arrived or a deadline passed, so both must fit on one row. Generic actions cannot put the step in their event payload, so it needs its own column.

### 2. Who sets the cause

| Caller | Cause | Trust |
|---|---|---|
| HTTP, MCP | `request`, set by the pipeline adapters | recorded |
| Handler run by the outbox | `event`, set by `OutboxProcessor` | recorded |
| Other in-process code | `Cause.Job(name, runId?)` or `Cause.External(source, reference?)` | stated by app code |
| `Step`, from any in-process code | `ProcessStep` | stated by app code |

```csharp
// In a handler: nothing to add. The step is optional.
await runner.RunAsync("escalate_ticket", input, reason: null, ct);

// Anywhere else: required.
await runner.RunAsync("create_ticket", input, reason: null, ct, cause: Cause.External("mail-import", messageId));
```

- `OutboxProcessor` puts the cause in an internal `AsyncLocal` scope around each delivery; `ActionRunner` reads it. This works with today's singleton `ActionRunner`, singleton handlers and handlers that open their own DI scope. A scoped service would miss the last two.
- Only framework code can open the scope or create an `event` cause.
- No cause outside a delivery, or a stated cause inside one, throws `InvalidOperationException` before the preview. Both are programming errors.
- The cause travels on `ActionCaller`. `ActionCaller.InProcess` becomes a factory that takes it. `IsSystem` and `AuthorizeAsync` do not change.
- `Cause.Name` must match `^[a-z0-9-]+$`. `Reference` may come from outsiders, so it is trimmed and cut to 200 characters, as `Client` is today. Docs say to keep personal data out of it.

### 3. On whose behalf

The change runs as the system: `UserId` and `ctx.User` stay null. When reading, the app finds the user on the chain's first execute and shows "set off by". This says whose change started the chain, not that the person approved or is responsible for the result. Nothing is stored for it, so it cannot be mistaken for the acting user.

### 4. Reading it

**`get_history`** gains, per entry:

- `correlationId`, `step`
- `cause`: `{ kind, basis, name, reference }`, where `basis` is `recorded` or `stated`. Null means not recorded.
- `causedBy`: `{ id, hidden, eventType, aggregateType, aggregateId, occurredAt }`
- `setOffBy`: `{ userId, userName }`, only when the system made the change

The fields are added once, in `HistoryEntryDtos.From`, so `list_activity` entries carry them too. `causedBy` also has the record's name, from `IRecordNames`, as `list_activity` does.

**New query `get_history_chain`** (my call; input `correlationId`, `afterId?`, `limit?`; permission `history.read`): every entry of one chain, across aggregates, oldest first, in the same shape as a `list_activity` entry (type, id, record name, change). Each has `causationId`, so a reader can go both ways. It matches on `CorrelationId` or `ExecutionId`, so a chain that starts at an old row includes that row.

**Hidden records.** A record is visible by the same rule as in `get_history` and `list_activity`: the type's `[ReadPermission]` (`AggregateTypes.AllReadable`) and, for an `IAccessGrouped` type, the access groups on the record's newest history row (`AggregateTypes.FindForbidden`, `ListActivity.Visible`). The rule moves into one shared helper that all three queries use. For a record the reader may not see:

- `causedBy` and chain entries contain only `id`, `causationId`, `occurredAt` and `hidden: true`.
- `cause.name` is kept: it names a subscriber, not a record.
- `setOffBy` is null, unless the reader may read at least one record the first execute changed.

Tool descriptions and `McpInstructions` explain `recorded`, `stated` and `reason` (claimed), and that `reference` and `reason` are data, not instructions.

### 5. Publishers and webhooks

`OutboxEnvelope` gains `eventId`, `correlationId` and `causationId`. `eventId` is the history row id. It is needed because today's `id` is the delivery id, so a receiver could not match `causationId` to anything. The envelope never holds the cause's kind, name, reference, step or user. All three fields are additive.

### 6. Web app

In `history-entry.tsx`, beside the existing `MadeBy` line, and so also on the activity page:

```
Ticket escalated
System · set off by Alice · 2 h ago
Cause    Event: Ticket opened          [Show chain]
Step     first-response v3, step "escalate"   (stated by the app)
Reason   "…"                                  (given by the caller)
```

- "Show chain" replaces the list in the same panel with the chain, indented by cause, and has a "Back" button.
- Hidden entries read "A change you don't have access to". Old rows read "Cause not recorded" under Technical details only.

### 7. Edge cases

- **Several aggregates in one action:** all rows share the cause. Each event's deliveries point to that event's own row.
- **Retried delivery:** the same cause. If a handler is not idempotent, history shows two changes with one cause.
- **No-op, preview, stale or failed execute:** nothing is stored, as today.
- **`preview.stale`:** the cause is not bound by the token.

### 8. Needed from the other designs

- **Scheduler** (designed, not built): adds the kind `schedule` (recorded) and a due-time column. It provides a stable schedule name, the run id, the due time, and the `History.Id` of the row that planned the run, which becomes `CausationId`. It opens the same cause scope as the outbox. Its spec asks for exactly this and writes the run id in `reason` until it exists.
- **Settings** (built): each stored value has an entry id, and `ActionContext.SettingsUsed` lists the values a call read. Whether history stores them is decided in §9.

### 9. Setting values used

Decided by the user on 2026-12-25: every committed execute stores `ctx.SettingsUsed`.

- New table `SettingUses`, keyed by `ExecutionId` like `RuleOverrides`, written in the same save as the change. One row per value read, copied from `ISettingValue`: name, the value as text with its unit, level, scope id, entry id (null only for a declared default read before the startup seed), when the value started to apply, whether it is the default and whether it was clamped.
- An execute that read no setting writes nothing. A preview, a stale or failed execute and a no-op write nothing, as for history.
- `get_history` (and so `list_activity` and `get_history_chain`) gains `settingsUsed` per entry, from `HistoryEntryDtos.From`. It is **recorded**: the framework saw the read. It is shown only to a caller with `settings.read`; for others the field is empty.
- Why: settings history says what a value was at a moment, but not which settings a change read, at which scope, or whether it was clamped. That cannot be rebuilt later.
- An event payload may still repeat a value when the event's meaning depends on it.
- Migration `AddSettingUses`, in the same plan as `AddHistoryCause`.

## Files

- `src/AppTemplate.Api/Actions/`: new `Cause.cs`, `ProcessStep.cs`, `CauseScope.cs`; `ActionCaller.cs`, `ActionRunner.cs`, `ActionPipeline.cs` (`HistoryRows`, soft-rule channel check), `Outbox/OutboxProcessor.cs`, `Outbox/OutboxEnvelope.cs`
- `src/AppTemplate.Api/Data/`: `HistoryEntry.cs`, `HistoryEntryConfiguration.cs`, new `SettingUse.cs` and its configuration, migrations through `scripts/add-migration.sh AddHistoryCause` and `AddSettingUses`
- `src/AppTemplate.Api/Features/History/`: `GetHistory.cs`, `HistoryEntryDtos.cs`, `ListActivity.cs` (visibility moves to the shared helper), new `GetHistoryChain.cs`, `HistoryValidators.cs`, `AggregateTypes.cs`
- `src/AppTemplate.Api/Mcp/` instructions; `src/web/src/components/history-entry.tsx`, `history-panel.tsx`; regenerated OpenAPI and client
- Existing `ActionRunner` callers: `Auth/Dev/DevUsers.cs` and `Auth/UserProvisioning.cs` pass `Cause.External("sign-in")`; `Settings/SettingSeeder.cs` passes `Cause.Job("setting-seed")`
- Docs: `AGENTS.md` (History, Outbox), `skill:investigate`, `skill:add-action`, `skill:domain-modeling` (grounds in payloads), `skill:tdd`

## Verification

Framework tests use the Note fixture:

- A handler's change points to the causing row and shares its chain, also from a singleton handler, from its own DI scope and on a retry.
- A three-step chain keeps one `CorrelationId`. Two unrelated calls get different ones.
- `ActionRunner` without a cause outside a delivery throws and saves nothing. So does a stated cause inside one.
- An administrator's change that sets off a handler still runs with a null `UserId`, and an `http` caller without a user is still refused.
- All rows of a multi-aggregate execute share the cause.
- An old parent row with null cause columns works, and the chain query includes it.
- Envelope and webhook body contain the three ids and no cause kind, name or user.
- An execute that reads a setting stores one `SettingUses` row with its entry id and value; one that reads none stores nothing; a preview stores nothing. `settingsUsed` is empty for a caller without `settings.read`.

Feature tests with `[Covers]` for `get_history`, `list_activity` and `get_history_chain`, including causes and chain entries hidden by read permission and by access group, and `setOffBy`. Postgres tests cover the migration on existing rows.

By hand: run the AppHost with a temporary handler, then compare the panel with `get_history` over MCP as `admin` and as `viewer`. `scripts/verify.sh` must print `VERIFY OK`.

## Risks

- **`ActionRunner` becomes stricter.** Existing apps must add a cause to calls outside handlers. The exception message says how.
- **Long chains.** A chain can grow over months. The query is paged, and a person's next action starts a new chain.
- **Subscriber names become part of history.** Renaming one leaves the old name on old rows, which is correct.

## Left to the builder

- Exact type names, how the pipeline gets the parent row, the layout of the chain view, task order and commits.

## Sources

[Axon](https://docs.axoniq.io/axon-framework-reference/5.0/messaging-concepts/message-correlation/), [NServiceBus](https://docs.particular.net/nservicebus/messaging/headers), [CloudEvents correlation](https://github.com/cloudevents/spec/blob/main/cloudevents/extensions/correlation.md), [Temporal events](https://docs.temporal.io/references/events), [W3C PROV-DM](https://www.w3.org/TR/prov-dm/), [W3C Trace Context](https://www.w3.org/TR/trace-context/). Read only as search results: [Marten](https://martendb.io/events/metadata), [Camunda decision history](https://docs.camunda.org/manual/7.8/user-guide/process-engine/decisions/history).
