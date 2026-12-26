# History Change Causes Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every new history row says what set the change off and which chain it belongs to, stores the setting values the change used, and people and agents can follow a chain across records.

**Architecture:** `History` gains six nullable cause columns, and a new `SettingUses` table is keyed by `ExecutionId`. The cause travels on `ActionCaller`: HTTP and MCP set `request`; `OutboxProcessor` opens an `AsyncLocal` cause scope around each delivery, so a handler's `ActionRunner` call gets `event`; any other in-process caller must state `Cause.Job` or `Cause.External`. The read side adds the fields once in `HistoryEntryDtos.From`, uses one shared visibility helper, and adds the query `get_history_chain`.

**Tech Stack:** .NET 10, EF Core 10 (Postgres plus SQLite for tests), FluentValidation, xUnit v3, Shouldly, React 19, TanStack Query, Playwright with a mocked Api.

**Spec:** `docs/superpowers/specs/2026-12-20-history-change-causes-design.md` (approved 2026-12-25). Read it before Task 1.

## Before Starting

- [ ] Work on branch `t3/history-change-causes`, which holds the approved spec on top of main `4a13442`.
- [ ] Run `scripts/verify.sh`. Expected: `VERIFY OK` before any change.

## Decisions That Refine the Spec

1. **The cause's basis is not stored.** It follows from the kind: `request` and `event` are `recorded`; `job` and `external` are `stated`. The scheduler adds `schedule` (recorded) later.
2. **A missing parent row is an exception, not an `AppError`.** The pipeline already turns an unhandled exception into `internal.unexpected` and commits nothing (`ActionPipeline.cs`, the remark above line 538).
3. **Chain entries use their own DTO**, `ChainEntryDto`, so a hidden entry can drop everything except `id`, `causationId` and `occurredAt`. A visible entry holds the same `HistoryEntryDto` as `get_history`.
4. **An unknown `correlationId`, or one whose entries are all hidden, returns an empty list.** An error would show that the chain exists.
5. **Both migrations land in one task**, because `ProviderModelTests` checks the two providers' models together.

## Global Constraints

- New `History` columns, all nullable: `CorrelationId` (Guid), `CausationId` (long), `CauseKind` (string, 20), `CauseName` (string, 200), `CauseReference` (string, 200), `Step` (JSON text). Indexes on `CorrelationId` and on `ExecutionId`. No backfill.
- `CauseKind` values are exactly `request`, `event`, `job` and `external`.
- `Cause.Name` matches `^[a-z0-9-]+$`. `Reference` is trimmed and cut to 200 characters, as `ActionCaller.Mcp` cuts `Client` (`ClientMaxLength = 200`).
- `CorrelationId` is the parent's `CorrelationId`, else the parent's `ExecutionId` (an old row), else the row's own `ExecutionId`.
- `CausationId` points to a `History.Id`, never to an outbox row.
- A cause never reaches `AuthorizeAsync`. `ActionCaller.IsSystem` keeps its meaning: `in_process` with no user.
- The envelope gains only `eventId`, `correlationId` and `causationId`. It never carries the cause's kind, name, reference, step, setting values or user.
- `setOffBy` is computed when history is read and never stored.
- `settingsUsed` is empty for a caller without `settings.read`. The system reads everything.
- Visibility is the same everywhere: the type's `[ReadPermission]` plus, for an `IAccessGrouped` type, the groups on the record's newest history row.
- Framework tests use only the Note fixtures (AGENTS.md, test rules). Examples in docs stay neutral: Projects, an order or a support ticket.
- Contract changes follow `skill:change-action-contract`: run `scripts/update-openapi.sh`, then `cd src/web && npm run gen:api`.
- Commits use Conventional Commits and end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Never push.

## Review Focus

1. **A handler that hands work to another thread or a later moment.** `Task.Run` inside a delivery must keep the cause, because `AsyncLocal` flows. Work queued to run after the delivery returns must throw, not save as "system, no cause". Tests: `RunAsync_InsideDeliveryViaTaskRun_KeepsEventCause` and `RunAsync_AfterScopeDisposed_Throws` (Task 3).
2. **Webhook-lane concurrency.** Up to 20 deliveries run at once, so one delivery's cause must never leak into another. Test: `CauseScope_ParallelScopes_EachSeesOwnCause` (Task 3).
3. **An outside reference with padding, newlines or 1,000 characters.** It is stored trimmed, at 200 characters, and never rejected. Test: `RunAsync_LongExternalReference_IsTrimmedAndCut` (Task 2).
4. **Probing for a chain.** An unknown `correlationId`, or a chain whose entries are all hidden, returns an empty list. Test: `Query_ChainCallerCannotSee_ReturnsEmpty` (Task 7).
5. **A handler that runs again on a retry.** The second change has the same cause and chain as the first. Test: `Drain_RetriedHandler_SecondChangeHasSameCause` (Task 3).

---

### Task 1: Schema for causes and setting uses

**Files:**
- Modify: `src/AppTemplate.Api/Data/HistoryEntry.cs`, `src/AppTemplate.Api/Data/HistoryEntryConfiguration.cs`, `src/AppTemplate.Api/Data/AppDbContext.cs`
- Create: `src/AppTemplate.Api/Data/SettingUse.cs`, `src/AppTemplate.Api/Data/SettingUseConfiguration.cs`
- Create (generated): migrations `AddHistoryCause` and `AddSettingUses`, through `scripts/add-migration.sh`
- Test: `tests/AppTemplate.Api.PostgresTests/MigrationTests.cs`

**Interfaces:**
- Produces, on `HistoryEntry` (init-only, all nullable): `Guid? CorrelationId`, `long? CausationId`, `string? CauseKind`, `string? CauseName`, `string? CauseReference`, `string? Step`. Constants: `CauseKindMaxLength = 20`, `CauseTextMaxLength = 200`. The constructor gains these six parameters at the end, all nullable.
- Produces `SettingUse` (table `SettingUses`): `long Id`; `Guid ExecutionId`; `string Name`; `string Value` (the `ISettingValue.Text`); `string Unit`; `string Level`; `Guid? ScopeId`; `Guid? EntryId`; `DateTimeOffset? StartsAt`; `bool IsDefault`; `bool Clamped`; `DateTimeOffset OccurredAt`. Constructor `SettingUse(Guid executionId, ISettingValue value, DateTimeOffset occurredAt)`. Index on `ExecutionId`. `AppDbContext.SettingUses`.

- [ ] **Step 1: Write the failing test** `Migrate_HistoryRowsBeforeCauses_KeepThemWithNullCause` in `MigrationTests`. Use `CreateEmptyDatabaseAsync`, migrate to the migration before `AddHistoryCause`, and insert one history row with SQL. Then migrate to the latest and assert that the row still exists, with `CorrelationId`, `CausationId` and `CauseKind` all null, and that the table `SettingUses` exists and is empty.
- [ ] **Step 2: Run it.** `DOCKER_HOST=unix://$XDG_RUNTIME_DIR/podman/podman.sock dotnet test --project tests/AppTemplate.Api.PostgresTests --filter "FullyQualifiedName~MigrationTests"`. Expected: FAIL, because the migration does not exist.
- [ ] **Step 3: Implement** the columns, the entity, both configurations (max lengths from the constants; `Step` as plain text holding JSON, as `Payload` is mapped) and the indexes. Pass `null` for the six new parameters at the one existing `new HistoryEntry(` call in `ActionPipeline.HistoryRows`. Then run `scripts/add-migration.sh AddHistoryCause` and `scripts/add-migration.sh AddSettingUses`.
- [ ] **Step 4: Run** the Postgres test above, then `dotnet test --project tests/AppTemplate.Architecture.Tests --filter "FullyQualifiedName~ProviderModelTests"`. Expected: PASS.
- [ ] **Step 5: Commit** `feat(history): add cause columns and the SettingUses table`.

### Task 2: Causes for requests and in-process callers

**Files:**
- Create: `src/AppTemplate.Api/Actions/Cause.cs`, `src/AppTemplate.Api/Actions/ProcessStep.cs`, `src/AppTemplate.Api/Actions/CauseScope.cs`
- Modify: `src/AppTemplate.Api/Actions/ActionCaller.cs`, `ActionRunner.cs`, `ActionPipeline.cs` (`HistoryRows` and the soft-rule check at line 275)
- Modify callers: `src/AppTemplate.Api/Auth/Dev/DevUsers.cs:99` and `Auth/UserProvisioning.cs:33` pass `Cause.External("sign-in")`; `Settings/SettingSeeder.cs:52` passes `Cause.Job("setting-seed")`
- Modify tests that call `RunAsync` or use `ActionCaller.InProcess`: `History/ActionRunnerTests.cs`, `History/ActionCallerTests.cs`, `Actions/PipelineTests.cs:360-362`, `Actions/GroupedAccessTests.cs`, `Actions/ActionRegistryTests.cs`, `Rules/HardRuleTests.cs`, `Rules/SoftRuleTests.cs`, `Features/History/GetHistoryTests.cs`, `Features/History/ListActivityTests.cs`. They pass `Cause.Job("test")`.
- Test: `tests/AppTemplate.Api.Tests/History/CauseTests.cs`

**Interfaces:**
- Produces (namespace `AppTemplate.Api.Actions`):
  - `public sealed record Cause`, with `string Kind`, `string? Name`, `string? Reference` and `internal long? CausationId`. Factories: `public static Cause Job(string name, string? runId = null)`, `public static Cause External(string source, string? reference = null)`, `internal static Cause Request { get; }` and `internal static Cause Event(string subscriber, long historyId)`. Constants `KindRequest = "request"`, `KindEvent = "event"`, `KindJob = "job"` and `KindExternal = "external"`. A `public string Basis` returns `recorded` for request and event and `stated` otherwise. A name that fails `^[a-z0-9-]+$` throws `ArgumentException`. The reference is trimmed and cut to 200 characters; an empty result becomes null.
  - `public sealed record ProcessStep(string Process, int Version, string Step, string? Instance)`, serialized with the app's JSON options into `History.Step`.
  - `internal static class CauseScope`, with `static Cause? Current` and `static IDisposable Enter(Cause cause)`, backed by `AsyncLocal<Cause?>`. Dispose restores the previous value.
  - `ActionCaller` gains `public Cause Cause { get; init; } = Cause.Request` and `public ProcessStep? Step { get; init; }`. The static property `InProcess` becomes `public static ActionCaller InProcess(Cause cause, ProcessStep? step = null)`. Line 275 compares `caller.Channel == ActionCaller.InProcessChannel`.
  - `ActionRunner.RunAsync(string action, object input, string? reason, CancellationToken ct, Cause? cause = null, ProcessStep? step = null)`. The rule, checked before the preview: if `CauseScope.Current` is set and `cause` is not null, or if `CauseScope.Current` is null and `cause` is null, throw `InvalidOperationException`. The message names `Cause.Job` and `Cause.External` and says that handlers pass none.
- `HistoryRows` writes `CauseKind`, `CauseName`, `CauseReference`, `Step` and `CausationId` from `caller.Cause` and `caller.Step`. For a cause without `CausationId`, `CorrelationId` is the row's own `executionId`. Task 3 adds the parent case.

- [ ] **Step 1: Write the failing tests** in `CauseTests` (Note fixture, `ApiTestBase`):
  - `Execute_OverHttp_StoresRequestCauseAndOwnChain`: one row, with `CauseKind == "request"`, `CauseName == null`, `CausationId == null` and `CorrelationId == ExecutionId`.
  - `Execute_OverMcp_StoresRequestCause`: `CauseKind == "request"`.
  - `RunAsync_JobCause_StoresStatedJob`: `Cause.Job("nightly-import", "run-7")` gives kind `job`, name `nightly-import` and reference `run-7`.
  - `RunAsync_ExternalCause_StoresSourceAndReference`: `Cause.External("mail-import", "msg-1")`.
  - `RunAsync_WithStep_StoresStepJson`: `new ProcessStep("first-response", 3, "escalate", "t-1")` gives `Step` JSON with those four values.
  - `RunAsync_NoCauseOutsideDelivery_ThrowsAndSavesNothing`: `Should.ThrowAsync<InvalidOperationException>`, then no history rows.
  - `RunAsync_LongExternalReference_IsTrimmedAndCut`: a reference of `"  " + new string('x', 1000) + "\n"` is stored as 200 `x` characters.
  - `CauseJob_InvalidName_Throws`: `Cause.Job("Nightly Import")` throws `ArgumentException`.
  - `RunAsync_JobCause_StillRunsAsSystem`: `UserId` is null and channel is `in_process`. Also assert `ActionCaller.InProcess(Cause.Job("x")).IsSystem` is true.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~CauseTests"`. Expected: FAIL (does not compile).
- [ ] **Step 3: Implement** the interfaces above, then update every caller listed under Files.
- [ ] **Step 4: Run** `dotnet build` (warnings are errors), then `dotnet test --project tests/AppTemplate.Api.Tests`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(history): record the cause of requests and in-process runs`.

### Task 3: Handlers inherit the event as their cause

**Files:**
- Modify: `src/AppTemplate.Api/Actions/Outbox/OutboxProcessor.cs` (`DeliverAsync`), `src/AppTemplate.Api/Actions/ActionPipeline.cs` (parent lookup before `HistoryRows`)
- Create fixtures in `tests/AppTemplate.Api.Tests/Fixtures/Notes/`: `ChainingNoteHandler.cs` (singleton, `[Subscriber("note-chainer")]`) and `ScopedChainingNoteHandler.cs` (`[Subscriber("note-chainer-scoped")]`, which opens its own `IServiceScopeFactory` scope). Both are registered only by the tests that need them, never in `NoteFixture.Register`.
- Test: `tests/AppTemplate.Api.Tests/History/EventCauseTests.cs`

**Interfaces:**
- Consumes: `Cause.Event`, `CauseScope.Enter` and `ActionRunner.RunAsync` from Task 2.
- `DeliverAsync` wraps only the `delivery(services, timeout.Token)` call in `using (CauseScope.Enter(Cause.Event(row.Subscriber, row.HistoryEntryId)))`. Use the history id property that `OutboxDelivery` already has.
- The pipeline, when `caller.Cause.CausationId` is set, reads that history row's `CorrelationId` and `ExecutionId` once per execute (no tracking). It sets `CorrelationId = parent.CorrelationId ?? parent.ExecutionId`. A missing row throws `InvalidOperationException`.
- Fixture behaviour: `ChainingNoteHandler` handles `NoteCreated` whose text starts with `chain`. It calls `RunAsync("fixture_edit_note", { noteId, text = "chained", expectedVersion }, null, ct)` with no cause. Copy the input shape from `EditNoteInput`. `NoteEdited` is not chained, so the chain ends.

- [ ] **Step 1: Write the failing tests** in `EventCauseTests`:
  - `Drain_HandlerRunsAction_PointsToCausingRow`: create note `chain 1` over HTTP, then `DrainOutboxAsync()`. The edit row has `CauseKind == "event"`, `CauseName == "handler:note-chainer"` (the subscriber key as stored), `CausationId == createRow.Id` and `CorrelationId == createRow.CorrelationId`.
  - `Drain_ScopedHandler_SameCause`: the same assertions with `ScopedChainingNoteHandler`.
  - `Drain_ThreeSteps_KeepOneCorrelation`: add a second fixture step (for example `NoteEdited` with text `chained` sends a lock through `fixture_lock_note`). Assert 3 rows that share one `CorrelationId` and point to each other in order.
  - `Drain_TwoUnrelatedCreates_DifferentCorrelations`.
  - `Drain_RetriedHandler_SecondChangeHasSameCause`: a handler that throws after its `RunAsync` on attempt 1. Advance `Factory.Time` past the backoff and drain again. Both edit rows have the same `CausationId` and `CorrelationId`.
  - `Drain_ParentIsOldRow_UsesItsExecutionId`: in a scope, set the create row's cause columns to null through `ExecuteUpdate` on the test's own `AppDbContext`. That is test setup, which `StateChangeTests` does not scan. Then drain. The child's `CorrelationId` equals the parent's `ExecutionId`.
  - `Drain_AdminCreate_HandlerChangeHasNoUser`: create the note signed in as an admin. The edit row's `UserId` is null.
  - `RunAsync_StatedCauseInsideDelivery_Throws`: a handler that passes `Cause.Job("x")`. The delivery fails, and its row's `LastError` contains `InvalidOperationException`.
  - `RunAsync_InsideDeliveryViaTaskRun_KeepsEventCause`: a handler that awaits `Task.Run(() => runner.RunAsync(...))` gives cause `event`.
  - `RunAsync_AfterScopeDisposed_Throws`: a handler that stores the call as a `Func<Task>` and the test invokes it after the drain. Expect `InvalidOperationException`.
  - `CauseScope_ParallelScopes_EachSeesOwnCause`: in a unit test, two `Task.Run`s each `Enter` a different cause, await a shared `TaskCompletionSource`, and read `Current`. Each sees its own.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~EventCauseTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the scope in `DeliverAsync` and the parent lookup in the pipeline.
- [ ] **Step 4: Run** the filter again, then the whole `tests/AppTemplate.Api.Tests` project. Expected: PASS.
- [ ] **Step 5: Commit** `feat(history): link a handler's change to the event that caused it`.

### Task 4: Store the setting values each change used

**Files:**
- Modify: `src/AppTemplate.Api/Actions/ActionPipeline.cs` (next to `db.RuleOverrides.AddRange`)
- Test: `tests/AppTemplate.Api.Tests/History/SettingUseTests.cs`

**Interfaces:**
- Consumes: `SettingUse(Guid executionId, ISettingValue value, DateTimeOffset occurredAt)` from Task 1, and `ctx.SettingsUsed`.
- The pipeline adds `db.SettingUses.AddRange(ctx.SettingsUsed.Select(v => new SettingUse(executionId, v, occurredAt)))` inside the existing `if (changes.Count > 0 || events.Count > 0)` block, so a no-op writes nothing.

- [ ] **Step 1: Write the failing tests**. Register `SettingRuleNoteFixture` in `ConfigureServices`.
  - `Execute_ActionReadsSetting_StoresOneUse`: run `SignNoteWithinLimit`. One `SettingUses` row has `Name == "test.limit"`, the history row's `ExecutionId`, the value text, and a non-null `EntryId` once seeding has run.
  - `Execute_ActionReadsNoSetting_StoresNone`: `fixture_create_note` gives zero rows.
  - `Preview_ActionReadsSetting_StoresNone`.
  - `Execute_Stale_StoresNone`: change the note between preview and execute.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~SettingUseTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the line above.
- [ ] **Step 4: Run** the filter again. Expected: PASS.
- [ ] **Step 5: Commit** `feat(history): store the setting values each change used`.

### Task 5: Ids in the envelope

**Files:**
- Modify: `src/AppTemplate.Api/Actions/Outbox/OutboxEnvelope.cs`, `OutboxProcessor.EnvelopeOf`
- Test: add to the existing publisher and webhook tests. Find them with `grep -rl OutboxEnvelope tests/AppTemplate.Api.Tests`.

**Interfaces:**
- `OutboxEnvelope` gains, at the end, `long EventId` (the `History.Id`), `Guid? CorrelationId` and `long? CausationId`. JSON names are `eventId`, `correlationId` and `causationId`. Document `EventId` as "the history row id; `causationId` of a later event points to it".

- [ ] **Step 1: Write the failing tests**:
  - `Drain_Publisher_EnvelopeHasEventAndChainIds`: `RecordingPublisher` gets `EventId == historyRow.Id` and `CorrelationId == historyRow.CorrelationId`.
  - `Deliver_Webhook_BodyHasIdsButNoCauseDetails`: the posted JSON has `eventId`, `correlationId` and `causationId`, and has no property named `cause`, `causeKind`, `causeName`, `step`, `settingsUsed` or `userId`.
- [ ] **Step 2: Run** the two tests. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** them again, plus `tests/AppTemplate.Api.PostgresTests --filter "FullyQualifiedName~Webhook"`. Expected: PASS.
- [ ] **Step 5: Commit** `feat(outbox): send event and chain ids to publishers and webhooks`.

### Task 6: Show causes in get_history and list_activity

**Files:**
- Create: `src/AppTemplate.Api/Features/History/HistoryVisibility.cs`
- Modify: `HistoryEntryDtos.cs`, `GetHistory.cs` (DTO records and tool description), `ListActivity.cs` (use the helper), `AggregateTypes.cs` (`FindForbidden` delegates to the helper)
- Regenerate: OpenAPI and `src/web/src/api/schema.d.ts`
- Test: `tests/AppTemplate.Api.Tests/Features/History/GetHistoryTests.cs`, `ListActivityTests.cs`

**Interfaces:**
- `internal static class HistoryVisibility`:
  - `IQueryable<HistoryEntry> Visible(ActionContext ctx, IQueryable<HistoryEntry> rows)`: the rule `ListActivity.Visible` has today, extended to every readable type.
  - `Task<HashSet<long>> VisibleIdsAsync(ActionContext ctx, IReadOnlyCollection<long> ids)`.
- `HistoryEntryDto` gains, after `OverriddenRules` and before `Payload`: `Guid? CorrelationId`, `long? CausationId`, `CauseDto? Cause`, `CausedByDto? CausedBy`, `SetOffByDto? SetOffBy`, `ProcessStepDto? Step` and `IReadOnlyList<SettingUseDto> SettingsUsed`.
- New records in `GetHistory.cs` next to `OverriddenRuleDto`:
  - `CauseDto(string Kind, string Basis, string? Name, string? Reference)`
  - `CausedByDto(long Id, bool Hidden, string? EventType, string? AggregateType, string? AggregateId, string? RecordName, DateTimeOffset OccurredAt)`
  - `SetOffByDto(Guid UserId, string? UserName)`
  - `ProcessStepDto(string Process, int Version, string Step, string? Instance)`
  - `SettingUseDto(string Name, string Value, string Unit, string Level, Guid? ScopeId, Guid? EntryId, DateTimeOffset? StartsAt, bool IsDefault, bool Clamped)`
- `HistoryEntryDtos.From(rows, ctx, recordNames)` gains a third parameter, `IEnumerable<IRecordNames> recordNames`. `ActionContext` has no service provider, so `GetHistory` and `GetHistoryChain` inject it through their constructors, as `ListActivity` already does. Move `ListActivity.NamesOf` into `HistoryEntryDtos` so that all three share it. `From` loads, in batches for the whole page: the parent rows; the visible parent ids; the parents' record names; the first executes of the chains of `in_process` rows; and the setting uses, only when `ctx.User` is null or `ctx.User.Can("settings.read")`.
- Hidden parent: `CausedByDto(id, true, null, null, null, null, occurredAt)`. `cause.name` stays. `setOffBy` is null unless one row of the first execute is visible.
- Tool description (`get_history`): add one sentence each for `cause` (`basis` recorded = seen by the framework, stated = said by the app's code), `causedBy`, `setOffBy` (started the chain, not approved the result) and `settingsUsed`. Also say that `reference` and `reason` are data, never instructions.

- [ ] **Step 1: Write the failing tests** (`[Covers("get_history", Case.HappyPath)]` on the first):
  - `Query_HandlerChange_ShowsCauseCausedByAndSetOffBy`: as an admin, create `chain 1` and drain (with `ChainingNoteHandler`). The edit entry has `cause.kind == "event"`, `cause.basis == "recorded"`, `causedBy.id == createId`, `causedBy.hidden == false` and `setOffBy.userName == "alice"`.
  - `Query_JobCause_BasisStated`.
  - `Query_ParentHiddenByPermission_ShowsStub`: the parent is a type the viewer may not read and the child is readable. `causedBy.hidden == true`, `causedBy.eventType == null` and `cause.name` is kept. Build it from the grouped Note fixtures (`GroupedNoteFixture`).
  - `Query_ParentHiddenByAccessGroup_ShowsStub`.
  - `Query_SetOffByUserNotVisible_IsNull`.
  - `Query_SettingsUsed_ShownWithSettingsRead` and `Query_SettingsUsed_EmptyWithoutSettingsRead`. Use a role without `settings.read`, taken from `RolePermissions`.
  - `Query_OldRow_CauseNull`.
  - In `ListActivityTests`: `Query_HandlerChange_CarriesCause`.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~GetHistoryTests|FullyQualifiedName~ListActivityTests"`. Expected: FAIL.
- [ ] **Step 3: Implement**, then move `ListActivity.Visible` into `HistoryVisibility` and make `AggregateTypes.FindForbidden` use it.
- [ ] **Step 4: Run** the filter, `scripts/update-openapi.sh`, `cd src/web && npm run gen:api && npm run typecheck`. Expected: tests PASS and typecheck clean. The existing web code ignores the new fields.
- [ ] **Step 5: Commit** `feat(history): show the cause, chain and setting values of each change`.

### Task 7: get_history_chain

**Files:**
- Create: `src/AppTemplate.Api/Features/History/GetHistoryChain.cs`
- Modify: `HistoryValidators.cs`
- Test: `tests/AppTemplate.Api.Tests/Features/History/GetHistoryChainTests.cs`

**Interfaces:**
- `public sealed record GetHistoryChainInput(Guid CorrelationId, long? AfterId = null, int? Limit = null)`, with limit 1 to 200 and default 50, as `ListActivity`.
- `public sealed record ChainEntryDto(long Id, long? CausationId, DateTimeOffset OccurredAt, bool Hidden, string? AggregateType, string? AggregateId, string? RecordName, HistoryEntryDto? Change)`
- `[Query("get_history_chain", "...", Permission = "history.read")]` `GetHistoryChain(IEnumerable<IRecordNames>) : IQuery<GetHistoryChainInput, IReadOnlyList<ChainEntryDto>>`. Rows: `CorrelationId == id || ExecutionId == id`, oldest first, paged with `AfterId`. A hidden row keeps only `Id`, `CausationId`, `OccurredAt` and `Hidden = true`. If every row on the page is hidden, or there are none, return an empty list.
- Description: "Every change in one chain of causes, across records, oldest first. Pass correlationId from a get_history or list_activity entry. causationId links each entry to the one that caused it. Entries the caller may not see are placeholders. Page with afterId."
- Validator: `Limit` in range, with code `history.limit_out_of_range` as in `GetHistoryInputValidator`; `CorrelationId` not empty, with code `history.field_required`.

- [ ] **Step 1: Write the failing tests**:
  - `[Covers("get_history_chain", Case.HappyPath)] Query_ThreeStepChain_ReturnsAllOldestFirst`: 3 entries with linked `causationId`s.
  - `[Covers("get_history_chain", "validation.failed")] Query_LimitTooLarge_ReturnsFieldError`.
  - `Query_ChainWithHiddenEntry_ShowsPlaceholder`: the entry is hidden, with `Change == null` and `AggregateType == null`.
  - `Query_ChainCallerCannotSee_ReturnsEmpty`, and `Query_UnknownCorrelation_ReturnsEmpty`.
  - `Query_ChainStartingAtOldRow_IncludesIt`.
  - `Query_AfterId_ReturnsNextPage`.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~GetHistoryChainTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the filter, `dotnet test --project tests/AppTemplate.Architecture.Tests` (CoverageTests), `scripts/update-openapi.sh` and `cd src/web && npm run gen:api`. Expected: PASS.
- [ ] **Step 5: Commit** `feat(history): add get_history_chain`.

### Task 8: Web app

**Files:**
- Modify: `src/web/src/components/history-entry.tsx`, `history-panel.tsx`, `src/web/src/api/queries.ts` (a `get_history_chain` query definition next to the history one)
- Test: `src/web/e2e/history.spec.ts`

**What to build** (layout from spec §6; follow `skill:frontend-feature` and AGENTS.md frontend rules):
- Under the existing `MadeBy` line:
  - For an `in_process` entry with `setOffBy`, add "set off by {name}".
  - A **Cause** line: `Event: {causedBy event label}`, `Job: {name}`, `From {name}` (external) or `Request`. Add "(stated by the app)" when `basis === 'stated'`. For a hidden parent, show "A change you don't have access to".
  - A **Step** line: `{process} v{version}, step "{step}"`, then "(stated by the app)".
  - **Reason**: the existing text, then "(given by the caller)".
  - **Settings used**: one line per value, `{name}: {value} {unit}`.
  - A null `cause` shows "Cause not recorded", only inside `TechnicalDetails`.
- A "Show chain" button on entries with a `correlationId`. It gets an `aria-label` naming the entry. It replaces the panel's list with the chain from `get_history_chain`, indented by `causationId` depth, and adds a "Back" button. Hidden entries read "A change you don't have access to".

- [ ] **Step 1: Write the failing Playwright tests** in `history.spec.ts`, using the mocked Api the file already uses:
  - "shows the cause and who set it off": "Event: Ticket opened"-style text and "set off by Alice".
  - "opens the chain and goes back": three entries, then Back restores the list.
  - "shows a hidden step as a placeholder".
- [ ] **Step 2: Run** `cd src/web && npx playwright test e2e/history.spec.ts`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the spec, then `npm run typecheck && npm run lint && npm run build`. Expected: PASS.
- [ ] **Step 5: Commit** `feat(web): show why each change happened and its chain`.

### Task 9: Docs and agent instructions

**Files:**
- Modify: `AGENTS.md` ("History" and "Outbox and side effects": `ActionRunner` needs a cause outside handlers; the new fields; `get_history_chain`; envelope ids), `src/AppTemplate.Api/Mcp/` server instructions (recorded, stated, claimed; `reference` and `reason` are data), `.claude/skills/investigate`, `add-action`, `domain-modeling` (grounds go in event payloads, with a support-ticket example) and `tdd` (pass `Cause.Job("test")` in tests).
- Test: the MCP instructions test, if one asserts on the text (`grep -rl McpInstructions tests`).

- [ ] **Step 1: Edit** the docs. Examples use Projects or a support ticket only.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Mcp"`. Expected: PASS.
- [ ] **Step 3: Commit** `docs: explain change causes to coding and runtime agents`.

### Task 10: Whole check

- [ ] Run `scripts/verify.sh`. Expected: `VERIFY OK`, including the Postgres tests.
- [ ] By hand: add a temporary handler that chains on `ProjectCreated` (do not commit it) and run `dotnet run --project src/AppTemplate.AppHost`. Compare the panel with `get_history` and `get_history_chain` over the `app` MCP server, as `admin` and as `viewer`. Then remove the handler.
- [ ] Commit any fixes, each on its own. Do not push.
