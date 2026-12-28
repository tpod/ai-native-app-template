# Durable Scheduler 1, Core: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** An action can plan another action for a later time, saved with the change that plans it; a worker runs it once, and people and agents can list, cancel, move and retry planned runs.

**Architecture:** A `ScheduledRuns` table holds runs that belong to the record they are about (the subject), which raises their events. `ctx.Schedule` adds a run to the action's own save. `SchedulerWorker` claims due runs like the outbox does and calls the action through `ActionRunner`; `ActionPipeline` marks the run done in the same save as its effect.

**Tech Stack:** .NET 10, EF Core 10 (Postgres, SQLite for the fast tests), FluentValidation, xUnit v3, Shouldly. No new package.

**Spec:** `docs/superpowers/specs/2026-12-20-durable-scheduler-design.md`

Part 1 of 3. Pause, resume, stop and release are [part 2](2026-12-28-durable-scheduler-2-control.md); the pages are [part 3](2026-12-28-durable-scheduler-3-web.md).

## Global Constraints

- Only `ActionPipeline` calls `SaveChanges`. `ScheduledRunStore` is the one new class that `StateChangeTests` allows, by name.
- Provider-specific SQL only in `src/AppTemplate.Api/Data`. Every migration through `scripts/add-migration.sh <Name>`, for both providers.
- Framework tests use the Notes fixture and never name the housing example. Example code in shared files sits between `example:start` and `example:end`.
- Purposes and group names match `^[a-z0-9-]+$`. Event names match `^[a-z_]+\.[a-z_]+$`.
- `schedule.*` events are not `IWebhookEvent`, and no payload holds the input or `Why`.
- The input of a run is `withheld` in every preview and is never returned by a query.
- Defaults (section `Scheduler`): poll 1 s, batch 10, lease 60 s, run timeout 30 s, 10 failures, backoff 10 s doubling to 1 h, rule wait 30 days, retention 90 days.
- Time comes from `TimeProvider`. Look up EF Core and Npgsql APIs before use (`AGENTS.md`, "Docs-lookup rule").
- Commit after each task with a Conventional Commit. `scripts/verify.sh` prints `VERIFY OK` at the end.

## Review Focus

Inputs the spec implies but does not name. Each has a test in the task given.

1. A repeated event delivery finishes the same work twice: the planned date must not move (task 11).
2. A repair is reopened and finished again: the second plan must work although a cancelled run with the same purpose exists (task 11).
3. A run times out but its save still commits afterwards: one effect, and the run ends as done (task 5).
4. A run plans its own purpose again: the old one ends as done and the new one is open (task 5).
5. An officer sees a repair of another building only because they live there: they must not cancel its run (task 11).

## Files

| File | Responsibility |
|---|---|
| `src/AppTemplate.Domain/Common/Scheduling/ScheduleGroup.cs` | A declared group with its limits, and `ScheduleGroupDeclarations` |
| `.../Scheduling/OnPause.cs`, `ScheduleEvents.cs` | What a pause does to a date; the events |
| `src/AppTemplate.Api/Data/ScheduledRun.cs`, `ScheduledRunConfiguration.cs` | The row, its state changes and its mapping |
| `src/AppTemplate.Api/Data/ScheduledRunStore.cs` | Claim, lease, wait, fail, delete old rows |
| `src/AppTemplate.Api/Actions/Scheduling/` | `SchedulableAttribute`, `IUpgradesInput`, `Due`, `RunPlan`, `RunPlanner`, `ScheduleCatalog`, `SubjectLoader`, `IManagesSchedule`, `SchedulerOptions`, `SchedulerProcessor`, `SchedulerWorker`, `ScheduleStartupReport`, `ScheduleErrors` |
| `src/AppTemplate.Api/Features/Scheduling/` | `ListScheduledRuns`, `CancelScheduledRun`, `MoveScheduledRun`, `RetryScheduledRun`, `FlagScheduledRun`, validators, DTOs |

---

### Task 1: A framework entity that belongs to any record

This proves the riskiest assumption first: an action that loads "some aggregate root" by type name and id.

**Files:**
- Modify: `src/AppTemplate.Domain/Common/IAggregateRoot.cs`, `AggregateRoot.cs`
- Create: `src/AppTemplate.Api/Data/IOwnedBySubject.cs`, `src/AppTemplate.Api/Actions/Scheduling/SubjectLoader.cs`
- Modify: `src/AppTemplate.Api/Actions/Preview/ChangeSetReader.cs` (`RootOf`)
- Test: `tests/AppTemplate.Api.Tests/Scheduling/SubjectTests.cs`, fixture `Fixtures/Notes/SubjectNoteFixture.cs`

**Interfaces — produces:**

```csharp
// IAggregateRoot; implemented explicitly by AggregateRoot<TId>, like IncrementVersion
void RaiseFrameworkEvent(IDomainEvent e);

public interface IOwnedBySubject { string SubjectType { get; } string SubjectId { get; } }

internal static class SubjectLoader
{
    // Tracked, without children. Null when the type or the record does not exist.
    public static Task<IAggregateRoot?> FindAsync(AppDbContext db, string type, string id, CancellationToken ct);
}
```

- [ ] **Step 1: Write the fixture and the failing tests.** The fixture registers an entity `NoteTag : IOwnedBySubject` without a foreign key, and the action `fixture_tag_any` : `IMutation<TagAnyInput(string SubjectType, string SubjectId, string Tag), IAggregateRoot>`. Its `Load` uses `SubjectLoader`, and its `Apply` adds a `NoteTag` and raises `NoteTagged` with `RaiseFrameworkEvent`.

| Test | Asserts |
|---|---|
| `Execute_NoteSubject_StoresHistoryOnTheNote` | the `History` row has `AggregateType` `Note`, the note's id, and `Version` + 1 |
| `Execute_GroupedSubject_StoresItsAccessGroups` | the row's `AccessGroups` equals the `GroupedNote`'s |
| `Execute_GroupedSubjectOutsideTheCallersGroups_IsForbidden` | `auth.record_forbidden`, 403 |
| `Execute_SubjectChangedSincePreview_IsStale` | `preview.stale`, reason `version_changed` |
| `Tools_ActionOverAnyRoot_IsListedWithItsSchema` | `preview_fixture_tag_any` is in `tools/list`, and the OpenAPI document builds |

- [ ] **Step 2: Run them.** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~SubjectTests"`. Expected: does not compile.
- [ ] **Step 3: Implement.** `SubjectLoader` finds the entity type in the model by CLR name among `IAggregateRoot` types, converts the id through the key property's value converter and calls `FindAsync`. `RootOf` resolves an `IOwnedBySubject` to the tracked root whose type name and `KeyOf` match, before it tries foreign keys. In `Load`, wrap with `OneOf<…>.FromT0(root)`: C# has no implicit conversion from an interface.
- [ ] **Step 4: Run them again.** Expected: pass. If the registry or the OpenAPI document refuses `IAggregateRoot` as the aggregate, extend `ActionRegistry.ValidateMutation`; do not add an aggregate for runs.
- [ ] **Step 5: Commit** `feat(actions): let a framework entity belong to any record`.

---

### Task 2: Runs, groups and the catalogue of schedulable actions

**Files:**
- Create: the `Domain/Common/Scheduling` files, `Data/ScheduledRun.cs`, `Data/ScheduledRunConfiguration.cs`, `Actions/Scheduling/SchedulableAttribute.cs`, `IUpgradesInput.cs`, `ScheduleCatalog.cs`, `ScheduleCatalogOptions.cs`
- Modify: `Data/AppDbContext.cs` (`DbSet<ScheduledRun> ScheduledRuns`), `Actions/ActionRegistry.cs`, `Actions/ActionDescriptor.cs`
- Create: migration `AddScheduledRuns`
- Test: `tests/AppTemplate.Api.Tests/Scheduling/ScheduledRunTests.cs`, `ScheduleCatalogTests.cs`; extend `ActionRegistryTests`

**Interfaces — produces:**

```csharp
public enum OnPause { MoveDate, KeepDate }

public sealed record ScheduleGroup(string Name, string Label, Setting<int> PerHour, Setting<int>? PerDay = null);
// ScheduleGroupDeclarations.In(Assembly | types): static readonly fields, as SettingDeclarations does

[AttributeUsage(AttributeTargets.Class)]
public sealed class SchedulableAttribute(int version) : Attribute { public int Version { get; } public string[] FormerNames { get; init; } = []; }

public interface IUpgradesInput { static abstract JsonObject UpgradeInput(int fromVersion, JsonObject input); } // one version up

public enum RunState { Planned, Done, Cancelled, NeedsAttention }   // part 2 adds Paused

public sealed class ScheduleCatalog
{
    public IReadOnlyList<ScheduleGroup> Groups { get; }
    public ScheduleGroup? FindGroup(string name);
    public SchedulableAction? FindByInput(Type inputType);          // for planning
    public SchedulableAction? FindByStoredName(string name);        // also a former name
}
public sealed record SchedulableAction(ActionDescriptor Action, int Version, Func<int, JsonObject, JsonObject>? Upgrade);
```

`ScheduledRun` (Api/Data, `IOwnedBySubject`), all setters private:

| Property | Type and rule |
|---|---|
| `Id` | `Guid`, not generated by the database |
| `SubjectType`, `SubjectId`, `Action`, `Purpose`, `Group` | text, 200 |
| `OpenKey` | `"{SubjectType}|{SubjectId}|{Purpose}"` while open (`Planned`, `NeedsAttention`), otherwise null; **unique index** |
| `PlannedBy` / `PlannedByHistoryId` | navigation to `HistoryEntry`, restrict on delete |
| `Input`, `InputVersion` | JSON text, `int` |
| `Why`, `DueRule` | text, 500 and 200 |
| `DueAt`, `LocalTime`, `TimeZone`, `OnPause` | moment; `TimeOnly?`; IANA id or null; enum as text |
| `State` | enum as text, **concurrency token** |
| `Attempts` | `int`, **concurrency token**; counts claims and every change by an action |
| `Failures`, `ReadyAt`, `FirstStartedAt`, `LeaseUntil`, `LastError`, `LastErrorCode`, `CompletedAt`, `ExecutionId` | bookkeeping; `LastError` 2000 |

Methods: `Plan(...)` (factory), `Replan(...)` returning `bool` changed, `Cancel(now)`, `Move(dueAt, rule)`, `Retry(now)`, `Flag(error)`, `Complete(now, executionId)`. Each except the factory raises `Attempts` by one and clears `LeaseUntil`, so that a worker still busy with the old claim cannot settle the changed run. `Replan`, `Move` and `Retry` also set `Failures` to 0, `FirstStartedAt` to null and `State` to `Planned`.

The unique index is on a nullable column and not a filtered index, because EF then sees that a finished run frees the key and orders the update before the insert.

- [ ] **Step 1: Write the failing tests.** `ScheduledRunTests`: `Replan_SameValues_ChangesNothing`; `Move_WhileClaimed_BumpsAttemptsAndDropsLease`; `Cancel_Planned_FreesTheKey` (`OpenKey` null, `CompletedAt` set). `ScheduleCatalogTests`: `FindByStoredName_FormerName_FindsTheAction`; `Build_GroupNameTwice_Throws`. `ActionRegistryTests`, one violation each: `[Schedulable]` on a query; version below 1; version 2 without `IUpgradesInput`; a former name that is also an action's name; two schedulable actions with one input type.
- [ ] **Step 2: Run them.** Filter `~Scheduling|~ActionRegistryTests`. Expected: does not compile.
- [ ] **Step 3: Implement**, with an index on `(Group, State, ReadyAt)` and one on `(Group, FirstStartedAt)`, then `scripts/add-migration.sh AddScheduledRuns`. The catalogue reads groups from the Domain assembly plus `ScheduleCatalogOptions.Types`, as `SettingCatalogOptions` does for settings.
- [ ] **Step 4: Run them and the architecture tests** (`dotnet test --project tests/AppTemplate.Architecture.Tests`). Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): add scheduled runs, groups and schedulable actions`.

---

### Task 3: Plan and cancel inside an action

**Files:**
- Create: `Actions/Scheduling/Due.cs`, `RunPlan.cs`, `RunPlanner.cs`
- Modify: `Actions/ActionContext.cs`, `Actions/ActionPipeline.cs`, `Actions/Preview/ChangeSetReader.cs`, `Domain/Common/CalendarDays.cs`, `ScheduleEvents.cs`
- Test: `tests/AppTemplate.Api.Tests/Scheduling/PlanRunTests.cs`, `Domain/CalendarDaysTests.cs`; `Infrastructure/ApiTestBase.cs`; fixture `Fixtures/Notes/PlannedNoteFixture.cs`

**Interfaces — produces:**

```csharp
public sealed record Due
{
    public static Due At(DateTimeOffset moment, string rule);
    public static Due After(TimeSpan period);                      // rule: "14 days after saving"
    public static Due WhenSaved(DateTimeOffset moment, string rule);
    public static Due Local(DateOnly day, TimeOnly time, string? zone = null);   // default Settings:TimeZone
}
public sealed record RunPlan
{
    public required string Purpose { get; init; }
    public required Due Due { get; init; }
    public required string Why { get; init; }
    public required ScheduleGroup Group { get; init; }
    public required OnPause OnPause { get; init; }
}
// ActionContext
public Task Schedule(IAggregateRoot subject, object input, RunPlan plan);
public Task CancelRuns(IAggregateRoot subject, string? purpose = null);
internal Guid? ScheduledRunId { get; init; }                       // the run that is executing now
// CalendarDays
public static DateTimeOffset MomentOf(DateOnly day, TimeOnly time, TimeZoneInfo zone);
// ApiTestBase
protected Task<(ApiResponse preview, ApiResponse execute)> PreviewAndExecuteLater(string action, object input, TimeSpan? later = null); // 1 s
```

Events, all version 1: `ScheduledRunPlanned` `schedule.run_planned` (`RunId`, `Action`, `Purpose`, `DueAt?`, `DueRule`), `ScheduledRunMoved` `schedule.run_moved` (same fields), `ScheduledRunCancelled` `schedule.run_cancelled` (`RunId`, `Action`, `Purpose`). `DueAt` is null when it follows the clock.

- [ ] **Step 1: Write the fixture.** `fixture_plan_note(noteId, due: "at"|"after"|"when_saved"|"local", …)` plans `fixture_stamp_planned_note`, which is `[Schedulable(1)]`; `fixture_unplan_note(noteId)` cancels; `PlannedNoteGroups.Test` has a per-hour setting with default 100. Register it from `ConfigureServices`, not from `NoteFixture`.
- [ ] **Step 2: Write the failing tests.**

| Test | Asserts |
|---|---|
| `Execute_Plan_StoresRunWithTheChange` | one `Planned` row; `PlannedByHistoryId` is the `schedule.run_planned` row; `DueAt` in UTC |
| `Preview_Plan_SavesNothingAndWithholdsTheInput` | no row; the change of field `input` has `after` = `withheld` |
| `Execute_StaleToken_PlansNothing` | no row |
| `ExecuteLater_EachFormOfDue_Succeeds` (theory over the four) | success with the clock 1 s further |
| `Preview_AfterOrWhenSaved_ShowsWhenSaved` | `dueAt` after = `when saved`; the event's `dueAt` is null; `dueRule` has the words |
| `Execute_SamePurposeAgain_MovesTheOpenRun` | still one row, same id, new date, event `schedule.run_moved` |
| `Execute_IdenticalPlan_ChangesNothing` | empty `changes`, no event |
| `Execute_Cancel_EndsTheRun` | `Cancelled`; a later plan with the same purpose succeeds |
| `Execute_InvalidInputPlanned_Fails` | `internal.unexpected`, no row |
| `Execute_InputOfAnActionThatIsNotSchedulable_Fails` | `internal.unexpected`; the log names `[Schedulable]` |
| `Execute_DeleteSubject_CancelsItsOpenRuns` | with `GroupedNote`, whose fixture deletes the row |
| `MomentOf_SkippedAndRepeatedTime` | Europe/London: 2027-03-28 01:30 gives 01:30 UTC; 2027-10-31 01:30 gives 00:30 UTC |

- [ ] **Step 3: Run them.** Filter `~PlanRunTests|~CalendarDaysTests`. Expected: does not compile.
- [ ] **Step 4: Implement.**
  - `RunPlanner` is created per call from the phase's scope. It checks the subject is tracked, finds the action by input type, runs its `IValidator`, serialises the input with the app's JSON options, takes the id from `ctx.NewId()` and raises the event on the subject.
  - `ChangeSetReader.Read` gains a second map beside `withheld`: properties per entity shown as `WhenSavedAttribute.Text`. The planner fills both. `ReadyAt`, `Attempts`, `Failures`, `FirstStartedAt`, `LeaseUntil`, `LastError`, `CompletedAt`, `ExecutionId`, `OpenKey` and `PlannedByHistoryId` of a `ScheduledRun` never appear, by a new `[Bookkeeping]` attribute on the property.
  - After `HistoryRows`, the pipeline sets `PlannedBy` of each run from the row of its event.
  - Before `ReadChangeSet`, in preview and execute, it cancels the open runs of every root in state `Deleted`. No query runs when nothing was deleted.
  - `CancelRuns` and `Schedule` ignore the run with id `ScheduledRunId`.
- [ ] **Step 5: Run them and the whole Api test project.** Expected: pass; no existing test changes.
- [ ] **Step 6: Commit** `feat(scheduler): plan and cancel runs inside an action`.

---

### Task 4: The cause `schedule`

**Files:**
- Modify: `Actions/Cause.cs`, `Data/HistoryEntry.cs`, `HistoryEntryConfiguration.cs`, `Actions/ActionPipeline.cs` (`HistoryRows`), `Features/History/GetHistory.cs` (`CauseDto`), `HistoryEntryDtos.cs`; migration `AddCauseDueAt`
- Test: `tests/AppTemplate.Api.Tests/Features/History/HistoryCauseTests.cs`

**Interfaces — produces:** `internal static Cause Schedule(string purpose, Guid runId, long plannedByHistoryId, DateTimeOffset dueAt)`; `Cause.KindSchedule = "schedule"`, basis `recorded`; `internal DateTimeOffset? Cause.DueAt`; column and `CauseDto.DueAt`, null for every other kind.

- [ ] **Step 1: Write the failing test** `RunAsync_InScheduleScope_RecordsTheRunAndJoinsTheChain`: inside `CauseScope.Enter(Cause.Schedule(...))`, `ActionRunner.RunAsync` without a cause gives a row with kind `schedule`, the purpose as name, the run id as reference, the due time, `CausationId` = the planning row and its `CorrelationId`.
- [ ] **Step 2: Run it.** Filter `~HistoryCauseTests`. Expected: does not compile.
- [ ] **Step 3: Implement**, then the migration. This adds a field to the `get_history`, `get_history_chain` and `list_activity` contracts: follow `skill:change-action-contract`, run `scripts/update-openapi.sh` and `npm run gen:api`.
- [ ] **Step 4: Run the test and `scripts/verify.sh web`.** Expected: pass.
- [ ] **Step 5: Commit** `feat(history): record a schedule as the cause of a change`.

---

### Task 5: Run due runs, once

**Files:**
- Create: `Data/ScheduledRunStore.cs`, `Actions/Scheduling/SchedulerOptions.cs`, `SchedulerProcessor.cs`, `SchedulerWorker.cs`, `SchedulerServiceCollectionExtensions.cs`
- Modify: `Actions/ActionCaller.cs`, `ActionRunner.cs`, `ActionPipeline.cs`, `ActionServiceCollectionExtensions.cs`; `tests/AppTemplate.Architecture.Tests/StateChangeTests.cs`; `ApiFactory.Settings` (`Scheduler:WorkerEnabled` = `false`), `ApiTestBase.cs`
- Test: `tests/AppTemplate.Api.Tests/Scheduling/RunScheduledTests.cs`

**Interfaces — produces:**

```csharp
internal sealed record ScheduledAttempt(Guid RunId, int Attempt);  // ActionCaller.ScheduledRun, null for other calls
// ActionRunner
internal Task<OneOf<ExecuteResponse, AppError>> RunScheduledAsync(string action, JsonObject input, string why, ScheduledAttempt attempt, CancellationToken ct);

public sealed class ScheduledRunStore(AppDbContext db)
{
    // newStarts: how many runs without FirstStartedAt may be taken; the others are retries. Task 7 computes it.
    Task<IReadOnlyList<Guid>> ClaimAsync(string group, int newStarts, int batchSize, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken ct);
    Task<int> RenewLeaseAsync(Guid id, int attempt, DateTimeOffset leaseUntil, CancellationToken ct);
    Task<int> FailAsync(Guid id, int attempt, string error, DateTimeOffset readyAt, CancellationToken ct);   // Failures + 1
    Task<int> WaitAsync(Guid id, int attempt, string error, DateTimeOffset readyAt, CancellationToken ct);   // Failures unchanged
    Task<int> DeleteFinishedBeforeAsync(DateTimeOffset cutoff, CancellationToken ct);                       // Done and Cancelled
}
public sealed class SchedulerProcessor { Task<int> RunOnceAsync(CancellationToken ct); Task<int> DrainAsync(CancellationToken ct); }
// ApiTestBase
protected Task<int> RunScheduledAsync();                            // DrainAsync
```

The claim takes rows in state `Planned` with `ReadyAt <= now` and no live lease, oldest `ReadyAt` first, except those whose subject has another run with a live lease or an earlier due run in the same group. It sets `LeaseUntil` and `FirstStartedAt` (when null), raises `Attempts`, and raises `Failures` when it takes over an expired lease: that run crashed its worker. `FailAsync` and `WaitAsync` match on id, `Planned` and the attempt, and clear the lease.

- [ ] **Step 1: Write the failing tests.**

| Test | Asserts |
|---|---|
| `Run_BeforeDue_DoesNothing` | `RunScheduledAsync()` is 0 |
| `Run_Due_ExecutesOnceAndMarksDone` | effect once; `Done`; `ExecutionId` matches the history row; the reason is `Why`; the cause is `schedule` |
| `Run_ActionChangesNothing_IsStillDone` | `Done`, no new history row, and a second drain runs nothing |
| `Run_CancelledDuringTheRun_HasNoEffect` | `BeforeNextSave` cancels the row; the effect is absent and the run is `Cancelled` |
| `Run_MovedDuringTheRun_KeepsTheNewPlan` | as above with a move; still `Planned` with the new date |
| `Run_CancelsItsSiblings_KeepsItself` | `CancelRuns(subject)` inside the run: others `Cancelled`, itself `Done` |
| `Run_ChangesAnotherRecord_KeepsWhyOnTheSubject` | the other record's history row has no `reason` |
| `Run_PlansItsOwnPurposeAgain_LeavesOneOpenRun` | the old one `Done`, a new one `Planned` |
| `Run_CrashedBeforeSave_RunsAfterTheLease` | a claimed row without a settle runs after 60 s; `Failures` is 1 |
| `Run_TimedOutButSavedLater_HasOneEffect` | the action outlives the timeout and commits; the retry does nothing; `Done` |
| `Run_TwoDueForOneRecord_RunsOneAfterTheOther` | both `Done`, in order of date |
| `Retention_FinishedRunsOlderThan90Days_AreDeleted` | also a run that needs attention stays |

- [ ] **Step 2: Run them.** Filter `~RunScheduledTests`. Expected: does not compile.
- [ ] **Step 3: Implement.**
  - In `ExecuteCoreAsync`, after the acknowledgement check, a call with `ScheduledRun` loads that row tracked. If its state is not `Planned` or its attempt differs, return `preview.stale` with `concurrent_write`; otherwise call `Complete(occurredAt, executionId)`.
  - The save branch then runs when there are changes, events **or** a scheduled run. With only the run there are no history, override or outbox rows, and the settings read are not stored.
  - Both contexts of a scheduled call get `ScheduledRunId`.
  - `SchedulerProcessor` follows `OutboxProcessor.DeliverAsync`: renew the lease, enter `CauseScope` with `Cause.Schedule`, run with a timeout, settle. The effect is settled by the save, so success needs no store call. `SchedulerWorker` follows `OutboxWorker` with one loop.
- [ ] **Step 4: Run them, the pipeline tests and `StateChangeTests`.** Expected: pass; `ActionPipeline` still has exactly one save.
- [ ] **Step 5: Commit** `feat(scheduler): run due actions once and mark them done in the same save`.

---

### Task 6: Runs that do not succeed

**Files:**
- Create: `Features/Scheduling/FlagScheduledRun.cs`, `SchedulingValidators.cs`, `Actions/Scheduling/ScheduleErrors.cs`
- Modify: `SchedulerProcessor.cs`, `ScheduleEvents.cs`
- Test: `Scheduling/RunFailureTests.cs`, `Features/Scheduling/FlagScheduledRunTests.cs`

**Interfaces — produces:**
- `flag_scheduled_run(runId, attempt, errorCode, error)`, permission `schedule.control`, returns the run. Event `schedule.run_needs_attention` (`RunId`, `Action`, `Purpose`, `ErrorCode`). The error text goes to `LastError` only: it can hold values of the record. The code also goes to `LastErrorCode`. The action refuses with `schedule.run_state` when the run is no longer at `attempt`, so the failure of an old plan never stops a run that a person has just moved.
- Errors: `schedule.run_not_found` (404); `schedule.run_state` (409, `details.state`, `details.allowed`).
- `Scheduling.LoadRun(Guid runId, ActionContext ctx)`: the tracked run and its tracked subject, shared by every action on a run.

- [ ] **Step 1: Write the failing tests**, one per row of the spec's outcome table:

| Test | Asserts |
|---|---|
| `Run_Throws_RetriesWithBackoff` | `ReadyAt` 10 s, then 20 s later; `DueAt` unchanged |
| `Run_TenthFailure_NeedsAttention` | state, `LastError`, event on the subject with the schedule cause |
| `Run_ConcurrentWrite_RetriesAndSucceeds` | `Done` after 10 s |
| `Run_HardRuleWithRetryAfter_WaitsWithoutFailure` | `ReadyAt` = `retryAfter`; `Failures` 0 |
| `Run_SoftRule_IsNeverOverridden` | no `RuleOverrides` row; `NeedsAttention` without `retryAfter` |
| `Run_RuleWaitBeyond30DaysAfterDue_NeedsAttention` | at the first run, not after waiting |
| `Run_DomainError_NeedsAttentionAtOnce` | the error's code in the event |
| `Run_InputInvalidByNow_NeedsAttention` | `validation.failed` |
| `Flag_RunMovedAfterTheFailure_LeavesTheNewPlan` | `schedule.run_state`; still `Planned` with the new date |
| `Run_ThrowsWithInputInTheMessage_StoresOnlyTheType` | `LastError` names the exception type; the message is in the log |
| `Run_FlagFails_TriesAgainAfterAnHour` | the row stays `Planned`; an error is logged |

- [ ] **Step 2: Run them.** Filter `~RunFailureTests|~FlagScheduledRunTests`. Expected: fail.
- [ ] **Step 3: Implement.** The processor decides from the `AppError`: `PreviewStale` counts as a failure and backs off; `RuleBlocked` and `RuleAcknowledgementRequired` wait when they have a retry time no later than `DueAt` + 30 days; everything else is flagged through `ActionRunner` inside the same cause scope, without a `ScheduledAttempt`. Move `OutboxProcessor.Backoff` to a shared `RetryBackoff.After(int failures, TimeSpan first, TimeSpan cap)`. `FlagScheduledRunTests` covers happy path, stale, `validation.failed`, `schedule.run_not_found` and `schedule.run_state` (a finished run).
- [ ] **Step 4: Run them and the outbox tests.** Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): retry, wait or ask for attention`.

---

### Task 7: Limits per group

**Files:** Modify `Data/ScheduledRunStore.cs`, `SchedulerProcessor.cs`. Test: `Scheduling/GroupLimitTests.cs`.

**Interfaces — produces:** `Task<IReadOnlyList<Guid>> ClaimWithinLimitAsync(string group, int perHour, int? perDay, int batchSize, DateTimeOffset now, DateTimeOffset leaseUntil, CancellationToken ct)`, which replaces the direct use of `ClaimAsync`.

- [ ] **Step 1: Write the failing tests.** With a limit of 5 and 12 due runs: `Run_AfterALongGap_StartsFivePerHour` (5, then 5 after one hour, then 2); `Run_PerDayReached_WaitsForTheNextDay`; `Run_RetryOfAStartedRun_IgnoresTheLimit`; `Run_LimitChanged_AppliesToTheNextClaim` (through `change_setting`); `Run_OtherGroup_IsNotHeldUp`.
- [ ] **Step 2: Run them.** Filter `~GroupLimitTests`. Expected: fail.
- [ ] **Step 3: Implement.** In one transaction: on Postgres take `pg_advisory_xact_lock(hashtext('schedule:' || group))`; count the group's `FirstStartedAt` in the last hour and, with a daily limit, the last 24 hours; claim with what is left. SQLite needs no lock. The processor reads the limits with `new SettingReader(new ActionContext(db, time, null, ct))`, so a clamped or planned value counts as everywhere else.
- [ ] **Step 4: Run them.** Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): limit the starts of a group`.

---

### Task 8: Deploys: input versions and unknown runs

**Files:**
- Create: `Actions/Scheduling/ScheduleStartupReport.cs`; `tests/AppTemplate.Architecture.Tests/SchedulableInputTests.cs` and folder `ScheduledInputs/`
- Modify: `SchedulerProcessor.cs`, `SchedulerWorker.cs`, `GuardConditions.cs`
- Test: `Scheduling/InputVersionTests.cs`

**Interfaces — produces:** `ScheduleCatalog.Resolve(ScheduledRun run)` → `OneOf<(ActionDescriptor Action, JsonObject Input), string>`: the runnable call, or why there is none.

- [ ] **Step 1: Write the failing tests.** `Run_OlderVersion_IsUpgradedStepByStep` (1 to 3); `Run_FormerName_RunsTheRenamedAction`; `Run_NewerVersionThanTheCode_NeedsAttention`; `Run_UnknownAction_NeedsAttention`; `Run_GroupNoLongerDeclared_NeedsAttention`; `Startup_OpenRunThatCannotRun_IsLogged` (one error per action, version and group, with the number of runs). Architecture: `SchedulableInputs_MatchTheirSnapshot`: for each schedulable action, the file `ScheduledInputs/<action>.json` holds its version and the input's JSON schema (`JsonSchemaExporter`); a difference with the same version fails and says to raise the version and add an upgrade step. It skips, like the other guards, when no action is schedulable.
- [ ] **Step 2: Run them.** Expected: fail.
- [ ] **Step 3: Implement.** Each round, the processor also claims due runs whose group is not in the catalogue, without a limit, only to flag them. The report runs once when the worker starts.
- [ ] **Step 4: Run both test projects.** Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): keep planned runs working across deploys`.

---

### Task 9: `list_scheduled_runs`

**Files:** Create `Features/Scheduling/ListScheduledRuns.cs`, `ScheduledRunDtos.cs`, `ScheduledRunVisibility.cs`. Modify `Auth/RolePermissions.cs`. Test: `Features/Scheduling/ListScheduledRunsTests.cs`.

**Interfaces — produces:**

```csharp
public sealed record ListScheduledRunsInput(string? SubjectType = null, string? SubjectId = null, string? Group = null,
    IReadOnlyList<RunState>? State = null, IReadOnlyList<RunDueFilter>? Due = null, /* paging, search, sort */) : IListInput<ScheduledRunSort>;
public enum RunDueFilter { Overdue, Upcoming, None }               // None: finished, or needs attention
public enum ScheduledRunSort { Due }                                // nearest first
public sealed record ScheduledRunDto(Guid Id, string SubjectType, string SubjectId, string? SubjectName, string Action, string Purpose,
    string Why, DateTimeOffset DueAt, string DueRule, DateTimeOffset? NextAttemptAt, string Group, RunState State, OnPause OnPause,
    int Failures, string? LastErrorCode, string? LastError, bool CanRun, bool CanManage, DateTimeOffset? CompletedAt);
```

- [ ] **Step 1: Write the failing tests.** Happy path; `validation.failed`; `history.unknown_aggregate_type`'s code and `auth.forbidden` for a subject type the caller may not read; `Query_UserOutsideTheGroup_SeesNothing`; `Query_AfterTheRecordMoved_OnlyTheNewGroupSeesIt`; `Query_TotalAndCounts_FollowAccess`; `Query_NeverReturnsTheInput`; `Query_RunOfAnUnknownAction_HasCanRunFalse`.
- [ ] **Step 2: Run them.** Expected: fail.
- [ ] **Step 3: Implement.** Visibility: the subject type is one of `AggregateTypes.AllReadable(ctx)`; for grouped types, the subject's newest `History` row has one of the caller's groups, with the same expression as `HistoryVisibility`. Share the expression; do not copy it. Names come from `IRecordNames`. Grant `schedule.read` to `Viewer`, `Member` and, inside the example markers, `Officer`.
- [ ] **Step 4: Run them, then `scripts/update-openapi.sh` and `npm run gen:api`.** Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): list planned runs`.

---

### Task 10: Cancel, move and retry

**Files:** Create `CancelScheduledRun.cs`, `MoveScheduledRun.cs`, `RetryScheduledRun.cs` in `Features/Scheduling/`, `Actions/Scheduling/IManagesSchedule.cs`. Modify `RolePermissions.cs`. Tests: one class per action.

**Interfaces — produces:**

```csharp
// Optional, one per subject type, found by itself like IRecordNames. Asked for a subject the caller may see; never for the system.
public interface IManagesSchedule { string SubjectType { get; } Task<IReadOnlySet<string>> Manageable(IReadOnlyCollection<string> subjectIds, ActionContext ctx); }
```

| Action (permission `schedule.manage`) | Input | Allowed states | Event |
|---|---|---|---|
| `cancel_scheduled_run`, destructive | `runId` | `Planned`, `NeedsAttention` | `schedule.run_cancelled` |
| `move_scheduled_run` | `runId`, `dueAt?`; without `dueAt`: now | `Planned`, `NeedsAttention` | `schedule.run_moved` |
| `retry_scheduled_run` | `runId` | `NeedsAttention` | `schedule.run_retried` (`RunId`, `Action`, `Purpose`) |

- [ ] **Step 1: Write the failing tests.** For each: happy path, stale, `validation.failed`, `schedule.run_not_found`, `schedule.run_state`, `auth.forbidden` (no read permission for the subject's type), `auth.record_forbidden` (outside its groups, and not in `Manageable`). Move also: `schedule.due_in_past` (422) for a date before now, and `ExecuteLater_WithoutDate_IsDueNow`. The date a person gives is exact, also for a run with a local time; the rule becomes `Moved by hand`.
- [ ] **Step 2: Run them.** Expected: fail.
- [ ] **Step 3: Implement** `CanManage` in the list with one call per subject type and page: `schedule.manage` and `Manageable`. The rest is in `Scheduling.LoadRun`: run, subject, `[ReadPermission]`, then `Manageable`. The pipeline's own group check covers the subject because it is tracked; `LoadRun` returns before it reveals the run's state. Grant `schedule.manage` to `Member` and, inside the markers, `Officer`.
- [ ] **Step 4: Run them, the architecture tests, and regenerate the OpenAPI document and client.** Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): cancel, move and retry planned runs`.

---

### Task 11: Example: an unanswered repair closes by itself

**Files:**
- Modify: `Domain/Repairs/RepairSettings.cs`; `Features/Repairs/RecordWorkDone.cs`, `ReopenRepair.cs`, `CloseRepair.cs`; `src/web/src/lib/change-labels.ts` or `housing-labels.ts`; `scripts/remove-example.sh`
- Create: `Domain/Repairs/RepairSchedules.cs`, `Features/Repairs/RepairSchedule.cs` (`IManagesSchedule`), `ScheduledInputs/close_repair.json`
- Test: `Features/Housing/Repairs/AutoCloseRepairTests.cs`; extend `HousingDemoDataTests`

**Values:**
- `RepairSettings.AutoCloseDays`: `repair.auto_close_days`, "Close a finished repair without an answer after", days, default 14, 1 ("The tenant needs time to answer.") to 60 ("After two months nobody expects an answer."), level building, `BuildingSettings.ChangePermission`.
- `RepairSettings.ClosingsPerHour`: `repair.closings_per_hour`, "Repairs that close by themselves, at most", per hour, default 200, 1 to 10000.
- `RepairSchedules.Closing = new("repair-closing", "Closing finished repairs", RepairSettings.ClosingsPerHour)`; purpose `close-unanswered-repair`; `Why` "Nobody said that the problem is still there"; `OnPause.MoveDate`.
- Due: the end of day `today + days` in `RepairClock`, rule `"{n} days after the work was done"`.

- [ ] **Step 1: Write the failing tests.**

| Test | Asserts |
|---|---|
| `WorkDone_NoAnswer_ClosesAfter14Days` | nothing on day 13; closed after the end of day 14; cause `schedule` |
| `WorkDone_ContractorCompletes_ChainReachesTheClosing` | `get_history_chain` runs from `work_order.completed` to `repair.closed` |
| `WorkDone_DeliveredTwice_KeepsTheDate` | the second, a day later, changes nothing |
| `Reopen_CancelsAndFinishingAgainPlansAnew` | two runs: `Cancelled` and `Planned` |
| `Close_ByHand_CancelsTheRun` | `Cancelled`; no run left due |
| `Run_HazardWithoutInvestigation_NeedsAttention` | `rule.blocked`; the officer sees it in the list |
| `WorkDone_BuildingHasItsOwnPeriod_UsesIt` | 7 days |
| `Reopen_ByTenant_PreviewHidesTheInput` | `withheld`; the tenant gets `auth.forbidden` from `list_scheduled_runs` |
| `Cancel_OfficerWhoOnlyLivesThere_IsForbidden` | `auth.record_forbidden` |
| `DemoData_AfterOneRun_LeavesNoOverdueRun` | no open run is due; at least one is planned |

- [ ] **Step 2: Run them.** Filter `~AutoCloseRepairTests|~HousingDemoDataTests`. Expected: fail.
- [ ] **Step 3: Implement.** `RecordWorkDone.Apply` plans only when its call moved the repair to `WorkDone`. `close_repair` gets `[Schedulable(1)]`. `Manageable` keeps the repairs in buildings where the caller is an officer. Add a finished, unanswered repair to the end of the demo steps, done yesterday. Add labels for the run's date, rule and state, so that the dialogs of these three actions show words; the removal script gets the new snapshot in its list.
- [ ] **Step 4: Run the Api tests and `scripts/verify.sh web`.** Expected: pass. Existing tests of the three actions change only where they count changes, events or history rows.
- [ ] **Step 5: Commit** `feat(repairs): close a finished repair that nobody answers`.

---

### Task 12: Behaviour on Postgres

**Files:** Create `tests/AppTemplate.Api.PostgresTests/ScheduledRunClaimTests.cs`, `ScheduledRunScaleTests.cs`.

- [ ] **Step 1: Write the tests** on the Notes fixture: `Claim_TwoWorkers_NeverTakeTheSameRun` (40 runs); `Claim_TwoWorkers_HoldTheGroupLimit` (limit 5, 40 due, both at once: 5 in total); `CancelAgainstRun_ManyRounds_HasOneWinner` (20 rounds: either cancelled without effect or done with it); `PlanTwice_AtTheSameMoment_OneWinsAndTheOtherIsStale`; `Run_WorkerStoppedBeforeTheSave_IsRecovered`.
- [ ] **Step 2: Write the scale test.** Insert 1,000,000 planned and 100,000 finished runs with `generate_series`, with history rows for their subjects. `Claim_AMillionWaiting_UsesTheIndex`: `EXPLAIN` of the claim has no sequential scan of `ScheduledRuns`. `List_AMillionRuns_UserWithOneGroup_AnswersInTime`: the first page within 2 s.
- [ ] **Step 3: Run them.** `DOCKER_HOST=unix://$XDG_RUNTIME_DIR/podman/podman.sock dotnet test --project tests/AppTemplate.Api.PostgresTests`. Expected: pass. If the claim scans, make its index partial (`State = 'Planned'`). If the list is too slow, add an index before changing the query, and record the measured time in the commit.
- [ ] **Step 4: Commit** `test(scheduler): check claims, limits and scale on Postgres`.

---

### Task 13: Telemetry, documentation, final check

**Files:** Create `Actions/Telemetry/SchedulerMetrics.cs`, `SchedulerTelemetry.cs`; test `Scheduling/SchedulerTelemetryTests.cs`. Modify `AGENTS.md`, `README.md`, `docs/roadmap.md` and the skills `add-action`, `change-action-contract`, `add-access-groups`, `add-setting`, `tdd`, `investigate`.

- [ ] **Step 1: Write the failing test** `Run_Done_EmitsSpanLinkedToThePlanningTrace`: span `schedule run {purpose}` with tags for action, group, attempt and outcome (`done`, `retry`, `wait`, `needs_attention`).
- [ ] **Step 2: Implement** the span and the meters `scheduler.runs` (by outcome and group), `scheduler.lateness`, `scheduler.overdue` and `scheduler.needs_attention`. Measure the last two at most once a minute.
- [ ] **Step 3: Document.** `AGENTS.md` gets a section "Scheduled runs" beside "Outbox and side effects" and the new files in the map; golden rule 10 stays. The skills say: plan in `Apply` (`add-action`); raise the version and add a step (`change-action-contract`); runs follow the record, and `IManagesSchedule` (`add-access-groups`); a changed setting does not move runs (`add-setting`); `RunScheduledAsync` and `PreviewAndExecuteLater` (`tdd`); start with `list_scheduled_runs` (`investigate`). Tick nothing in the README until part 3 is done.
- [ ] **Step 4: Try it.** Start the AppHost, finish a repair, move its run to one minute ahead, restart the AppHost and see it close once in `get_history`.
- [ ] **Step 5: Run `scripts/verify.sh`.** Expected: `VERIFY OK`. Then run `scripts/remove-example.sh` in a separate worktree, followed by `scripts/verify.sh`. Expected: `VERIFY OK`.
- [ ] **Step 6: Commit** `docs(scheduler): describe scheduled runs`.
