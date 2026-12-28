# History Chain View Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** "Show chain" says first whether a chain is over, and draws what happened and what is still to come as one tree.

**Architecture:** `get_history_chain` returns an object: the state of the whole chain, and a page of changes (one per execute), each with its entries and with the steps it set off that are not changes. The steps come from open outbox deliveries, planned runs and later history of the same record. The web app turns that answer into a tree with pure functions and draws it in the existing history panel.

**Tech Stack:** .NET 10, EF Core (SQLite in the fast tests, Postgres at run time), React 19, TanStack Query, Tailwind tokens, shadcn/ui, Vitest, Playwright with a mocked Api. No new package and no migration.

**Spec:** `docs/superpowers/specs/2026-12-28-history-chain-view-design.md`

Follow `skill:tdd`, `skill:change-action-contract` and `skill:frontend-feature`. Paths below are from the repository root; `H` is `src/AppTemplate.Api/Features/History`, `T` is `tests/AppTemplate.Api.Tests/Features/History`, `W` is `src/web/src`.

## Global Constraints

- `get_history_chain` keeps its name, input and permission (`history.read`). `limit` counts changes: 50 by default, at most 200.
- The number of database queries does not grow with the length of the chain. No provider-specific SQL, no migration.
- A step shows only what the caller may see: hidden when its entry is hidden; `why` and a run's `error` need `schedule.read`; a handler's `error` needs `outbox.read`.
- Framework code and its tests never name the housing example. Api tests use the Note fixtures. This repository is public: keep every example neutral.
- Tailwind tokens and existing components only; never edit `W/components/ui/*` or `W/api/schema.d.ts` by hand.
- Motion is 150 ms, ease-out, opacity and transform only. Nothing relies on colour alone. It works at 375 px.
- Moments go through `formatDay` and `formatMoment` (`W/lib/app-time.ts`).
- Hidden changes read "A change you don't have access to".
- After a contract change: `scripts/update-openapi.sh`, then `cd src/web && npm run gen:api`.
- Do not push.

## Review Focus

1. A run is moved twice, each time in another chain: the first chain names the first move, and the second chain the second (task 3).
2. A run is moved by a change of the same chain: it shows once, at the newer change, and never as "Moved" (task 3).
3. One change planned several runs and only some are over: the state is `waiting`, with the nearest date (task 4).
4. The run's date passes while the panel is open: "Waiting until" becomes "Overdue" without a reload (task 6).
5. The opened change is on a page that is not loaded yet: the panel shows the chain without an error, and "Load more" reaches it (task 6).

## Files

| File | Responsibility |
|---|---|
| `H/GetHistoryChain.cs` | The query: which changes are on the page, and who may see them |
| `H/ChainDtos.cs` (new) | The records of the answer |
| `H/ChainSteps.cs` (new) | Finds the steps of a chain and where each hangs |
| `H/ChainStatus.cs` (new) | Works out the state from the steps, without a database |
| `H/HistoryEntryDtos.cs`, `H/GetHistory.cs` | `chainPlanned` |
| `W/lib/chain.ts` (new) | Pure functions: tree, folding, words, when to read again |
| `W/components/chain-tree.tsx` (new) | Draws the tree; knows nothing of the panel |
| `W/components/chain-status.tsx` (new) | The box with the state |
| `W/components/history-chain.tsx`, `history-panel.tsx`, `history-entry.tsx` | Loading, Back, which change was opened |

---

### Task 1: Offer the chain also while a run is planned in it

**Files:**
- Modify: `H/GetHistory.cs`, `H/HistoryEntryDtos.cs`, `W/components/history-entry.tsx`
- Modify, add `chainPlanned: 0` to the mocks: `src/web/e2e/{history,activity,buildings,contractors,record-pages}.spec.ts`
- Test: `T/HistoryCauseTests.cs` or a new `T/ChainPlannedTests.cs`, `src/web/e2e/history.spec.ts`

**Interfaces:**
- Produces: `HistoryEntryDto.ChainPlanned` (`int`, directly after `ChainChanges`): the open runs (`Planned`, `Paused`, `NeedsAttention`) whose `PlannedBy` entry is in the chain, hidden ones included. JSON `chainPlanned`.

- [ ] **Step 1: Write the failing tests** in `ChainPlannedTests : ScheduleTestBase`

```csharp
[Fact] public async Task Query_ChangePlannedARun_CountsIt()            // Plan(new { subjectId = id })
    // newest entry: chainChanges 1, chainPlanned 1
[Fact] public async Task Query_RunIsDone_CountsNothing()               // PlanAndWait("stamp"), RunScheduledAsync()
    // the planning entry: chainChanges 2, chainPlanned 0
[Fact] public async Task Query_RunMovedByAnotherChain_CountsItThere()  // move_scheduled_run
    // the planning entry: chainPlanned 0; the moving entry: chainPlanned 1
```

Read them with `Query("get_history", new { aggregateType = "Note", aggregateId = id })`.

- [ ] **Step 2: Run them.** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ChainPlannedTests"`. Expected: FAIL, no property `chainPlanned`.
- [ ] **Step 3: Implement** `ChainPlannedAsync(rows, ctx)` beside `ChainSizesAsync`: one grouped query over `ScheduledRuns` joined through `PlannedBy.CorrelationId`. Document the field on the DTO, and in the description of `get_history`: "chainPlanned is how many planned runs of the chain are still open".
- [ ] **Step 4: Run the tests again.** Expected: PASS.
- [ ] **Step 5: Regenerate the client**, add `chainPlanned: 0` to the five mocks, and extend the browser test `offers the chain only of a change that is not alone in it` with an entry that has `chainChanges: 1, chainPlanned: 1`: its button `Show chain of Changed` is visible.
- [ ] **Step 6: Implement in `history-entry.tsx`**: `chained = Number(entry.chainChanges) > 1 || Number(entry.chainPlanned) > 0`, and correct the comment above it.
- [ ] **Step 7: Check.** `cd src/web && npm run typecheck && npx playwright test e2e/history.spec.ts`. Expected: all pass.
- [ ] **Step 8: Commit** `feat(history): offer "Show chain" while a run is still planned`

### Task 2: One change per execute

**Files:**
- Create: `H/ChainDtos.cs`
- Modify: `H/GetHistoryChain.cs`, `H/HistoryValidators.cs` (the limit counts changes), `W/api/queries.ts`, `W/components/history-chain.tsx`
- Test: `T/GetHistoryChainTests.cs`, `src/web/e2e/history.spec.ts`

**Interfaces:**
- Produces:

```csharp
public sealed record ChainDto(ChainStatusDto? Status, IReadOnlyList<ChainChangeDto> Changes);
public sealed record ChainChangeDto(
    long Id, Guid ExecutionId, Guid? CausedBy, DateTimeOffset OccurredAt, bool Hidden, int HiddenEntries,
    IReadOnlyList<ChainEntryDto> Entries, IReadOnlyList<ChainStepDto> Steps);
public sealed record ChainEntryDto(string AggregateType, string AggregateId, string? RecordName, HistoryEntryDto Change);
```

  `ChainStatusDto` and `ChainStepDto` are the records of tasks 4 and 3. Until then leave `Status` and `Steps` out of the records.
- `W/api/queries.ts`: `ChainChange = QueryResult<'get_history_chain'>['changes'][number]`; `chainOf` pages on `last.changes`.

- [ ] **Step 1: Rewrite the tests** of `GetHistoryChainTests` for the new shape. `Chain(input)` returns the items of `changes`. Keep every existing case, and assert:

```csharp
// Query_ThreeStepChain_ReturnsAllOldestFirst
chain.Select(c => c.GetProperty("id").GetInt64()).ShouldBe(rows.Select(r => r.Id));
chain[0].GetProperty("causedBy").ValueKind.ShouldBe(JsonValueKind.Null);
chain[1].GetProperty("causedBy").GetGuid().ShouldBe(rows[0].ExecutionId);
chain[1].GetProperty("entries")[0].GetProperty("change").GetProperty("eventType").GetString().ShouldBe("note.edited");
// Query_ChainWithHiddenEntry_ShowsPlaceholder
hidden.GetProperty("hidden").GetBoolean().ShouldBeTrue();
hidden.GetProperty("hiddenEntries").GetInt32().ShouldBe(1);
hidden.GetProperty("entries").GetArrayLength().ShouldBe(0);
```

  Add these, arranging several rows in one execute with an action of `Fixtures/Notes/MultiNoteFixtures.cs`:

```csharp
Query_ExecuteWithTwoEvents_IsOneChange             // entries: 2, in the order of their ids; id: the lowest
Query_CausedByTheSecondEntryOfItsParent_NamesTheExecute   // causedBy = the parent's executionId
Query_ExecuteWithAHiddenRecord_ShowsTheOther       // hidden false, entries 1, hiddenEntries 1
Query_LimitOne_ReturnsAWholeChange                 // both entries of one execute; afterId gives the next change
```

- [ ] **Step 2: Run them.** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~GetHistoryChainTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.** Page over `GroupBy(h => h.ExecutionId)` with its lowest id, `Where(lowest > afterId)`, ordered by it; then load the rows of those executes and, for `causedBy`, the `ExecutionId` of each `CausationId`. A chain the caller may see nothing of returns no changes. Keep the comment about full pages of placeholders.
- [ ] **Step 4: Run the tests.** Expected: PASS.
- [ ] **Step 5: Regenerate the client and keep the page working**: `history-chain.tsx` draws the entries of every change in today's list. Adapt the mocks of `history.spec.ts` with a helper `changeOf(n, causedBy, entries)`. Its existing chain tests stay green.
- [ ] **Step 6: Check.** `scripts/verify.sh build`, `cd src/web && npm run typecheck && npx playwright test e2e/history.spec.ts`, and the filter `FullyQualifiedName~Mcp|FullyQualifiedName~OpenApi`. Expected: all pass.
- [ ] **Step 7: Commit** `feat(history)!: return a chain as changes, one per execute`, with the footer `BREAKING CHANGE: get_history_chain returns an object with changes instead of a list of entries, and limit counts changes.`

### Task 3: The steps that are not changes

**Files:**
- Create: `H/ChainSteps.cs`
- Modify: `H/ChainDtos.cs`, `H/GetHistoryChain.cs`
- Test: `T/ChainStepsTests.cs` (new, `: ScheduleTestBase`; also registers `ChainingNoteHandler` and `FlakyNoteHandler` as singletons)

**Interfaces:**
- Produces:

```csharp
public enum ChainStepKind { Handler, Run }
public enum ChainStepState { Working, Retrying, GaveUp, Planned, Paused, NeedsAttention, CalledOff, Moved, Done }
public sealed record ChainStepDto(
    ChainStepKind Kind, ChainStepState State, bool Hidden, string? Name, string? Action, Guid? RunId, DateTimeOffset? DueAt, string? DueRule,
    DateTimeOffset? NextAttemptAt, string? Why, string? ErrorCode, string? Error, ChainStepEndDto? EndedBy);
public sealed record ChainStepEndDto(Guid CorrelationId, Guid ExecutionId, DateTimeOffset OccurredAt, Guid? UserId, string? UserName);

internal static class ChainSteps
{
    /// <summary>Every step of the whole chain, by the execute it hangs on.</summary>
    public static Task<ILookup<Guid, ChainStepDto>> FindAsync(Guid chain, ActionContext ctx);

    /// <summary>The step without the texts this user may not read. Null is the system, which may read all.</summary>
    internal static ChainStepDto Limit(ChainStepDto step, CurrentUser? user);
}
```

- [ ] **Step 1: Write the failing tests.** Each reads the steps of the change named:

| Test | Arrange | Assert |
|---|---|---|
| `Handler_NotDeliveredYet_IsWorking` | create a note, no drain | kind `handler`, name `note-flaky`, state `working` |
| `Handler_Failed_IsRetrying` | `FailTimes = 1`, drain | `retrying`, `nextAttemptAt` = now + 10 s |
| `Handler_FailedTenTimes_GaveUp` | `FailCreated = true`, drain and advance 1 h, ten times | `gave_up`, no `nextAttemptAt` |
| `Handler_Done_IsNoStep` | drain | no steps |
| `Publisher_Pending_IsNoStep` | register `RecordingPublisher`, no drain | no `handler` step for it |
| `Run_Planned_HangsOnThePlanningChange` | `Plan(new { subjectId })` | `planned`, name `stamp`, action `fixture_stamp_planned_note`, `dueAt`, `dueRule`, `why` "Nobody stamped the note" |
| `Run_FailedOnce_SaysWhenItIsTriedAgain` | `act_throw`, one run | `planned`, `nextAttemptAt` = now + 10 s |
| `Run_PausedAndResumed_HasTheNewDate` | `onPause = "move_date"`, `pause_schedule`, 1 h, `resume_schedule` | `paused`, then `planned` with `dueAt` 1 h later |
| `Run_NeedsAttention_HangsOnThatEntry` | plan for a note that does not exist, one day later | the step is on the change with `schedule.run_needs_attention`, not on the planning one; `errorCode` `note.not_found` |
| `Run_CalledOffInAnotherChain_NamesWho` | `fixture_unplan_note` | `called_off`, `endedBy` has that execute, its chain and its user |
| `Run_MovedTwice_NamesTheFirstMove` | `move_scheduled_run` twice | first chain: `moved`, `endedBy` the first move; second chain: `moved`, the second move; third chain: `planned` |
| `Run_MovedWithinTheChain_ShowsOnce` | move, then give the moving entry the first chain's `CorrelationId` (test setup) | one step in the whole chain: `planned`, on the moving change |
| `Run_CalledOffAndItsRowDeleted_IsStillCalledOff` | unplan, then delete the `ScheduledRuns` row | `called_off` with `endedBy` |
| `Run_MadeAChange_IsNoStep` | `PlanAndWait("stamp")`, run | no steps; two changes |
| `Run_ChangedNothing_IsDone` | `act_nothing`, run | `done` |
| `Step_OfAHiddenChange_SaysOnlyKindAndState` | grouped note `copy:team:b` in `team:a` with a planned run; bob of `team:b` | `hidden` true; every field but `kind` and `state` null |
| `Limit_WithoutPermissions_HidesWhyAndErrors` | `ChainSteps.Limit` with a run step, a handler step and a `CurrentUser` without roles | `why`, `error` null on both; `dueAt`, `dueRule`, `errorCode` unchanged |
| `Limit_TheSystem_HidesNothing` | the same steps, user null | both unchanged |

  The last two call the function directly, because every role that has `history.read` also has `schedule.read`.

- [ ] **Step 2: Run them.** Filter `FullyQualifiedName~ChainStepsTests`. Expected: FAIL.
- [ ] **Step 3: Implement `FindAsync`** with this order of rules for a run, starting from each `schedule.run_planned` and `schedule.run_moved` entry `e` of the chain, whose `runId` is in the payload:

  1. Find the first later `schedule.run_moved` or `schedule.run_cancelled` entry of the same record with the same `runId`.
  2. It is a move in this chain: no step; that entry has its own. It is any other: `moved` or `called_off`, with `endedBy`.
  3. There is none, and the run's row is open: its state, date, rule, purpose and action from the row; `nextAttemptAt` when it is planned and `ReadyAt != DueAt`.
  4. The row is done and no entry has its `ExecutionId`: `done`. Otherwise: no step.
  5. It hangs on the newest `schedule.run_needs_attention` entry of this chain with that `runId`, or else on `e`. Its visibility is that of `e`.

  A handler's step comes from `OutboxDeliveries` with a subscriber that starts with `handler:` and a status other than `Done`: `Dead` is `gave_up`; `Pending` with `Attempts > 0` is `retrying`; the rest is `working`. `Name` is the key without `handler:`.

- [ ] **Step 4: Add `Steps` to `ChainChangeDto`** and fill it in `GetHistoryChain`. Run the tests of step 1 and `GetHistoryChainTests`. Expected: PASS.
- [ ] **Step 5: Regenerate the client**, add `steps: []` to `changeOf` in `history.spec.ts`, `npm run typecheck`. Expected: clean.
- [ ] **Step 6: Commit** `feat(history): show the open and called-off steps of a chain`

### Task 4: The state of the whole chain

**Files:**
- Create: `H/ChainStatus.cs`
- Modify: `H/ChainDtos.cs`, `H/GetHistoryChain.cs`
- Test: `T/ChainStatusTests.cs` (new, plain unit tests), `T/GetHistoryChainTests.cs`

**Interfaces:**
- Consumes: `ChainSteps.FindAsync`, `ChainStepDto`.
- Produces:

```csharp
public enum ChainState { NeedsAttention, Working, Waiting, Paused, Finished }
public sealed record ChainStatusDto(
    ChainState State, int OpenSteps, string? NextAction, DateTimeOffset? NextAt,
    int Changes, int HiddenChanges, int Records, DateTimeOffset StartedAt, DateTimeOffset LastChangeAt);
internal static class ChainStatus
{
    public static (ChainState State, int OpenSteps, string? NextAction, DateTimeOffset? NextAt) Of(IReadOnlyCollection<ChainStepDto> steps);
}
```

- [ ] **Step 1: Write the failing unit tests** as one `[Theory]` over step states: none → `Finished`; `Planned` → `Waiting`; `Paused, Paused` → `Paused`; `Paused, Planned` → `Waiting`; `Planned, Retrying` → `Working`; `Working, NeedsAttention` → `NeedsAttention`; `GaveUp` → `NeedsAttention` with `OpenSteps` 0; `CalledOff`, `Moved`, `Done` → `Finished`. And:

```csharp
Of_SeveralPlannedRuns_NamesTheNearest       // NextAt and NextAction of the earliest DueAt
Of_Retrying_SaysWhenItIsTriedAgain          // NextAt = the earliest NextAttemptAt, NextAction null
Of_HiddenPlannedRun_HasNoDate               // Waiting, NextAt null
```

- [ ] **Step 2: Write the failing query tests** in `GetHistoryChainTests`: `Status_CoversTheWholeChainOnEveryPage` (with `limit = 1`: 3 changes, 1 record, `startedAt` and `lastChangeAt` of the first and last row), `Status_CountsHiddenChanges` (2 changes, 1 hidden, 1 record), and `status` is null for an unknown chain and for one the caller may see nothing of.
- [ ] **Step 3: Run them.** Filter `FullyQualifiedName~ChainStatusTests|FullyQualifiedName~GetHistoryChainTests`. Expected: FAIL.
- [ ] **Step 4: Implement.** `NextAt` and `NextAction` come from the steps that decide the state. `Records` counts records the caller may see. Take the times from the first and last row by id: SQLite cannot order a `DateTimeOffset`.
- [ ] **Step 5: Update the description** of `get_history_chain`: it returns `status` (is the chain over, and what comes next) and `changes`, each with `entries`, `causedBy` and `steps`; hidden changes and steps; page with `afterId` = the id of the last change.
- [ ] **Step 6: Run the tests, regenerate the client, extend the mocks, typecheck.** Expected: PASS and clean.
- [ ] **Step 7: Commit** `feat(history): say whether a chain is over and what comes next`

### Task 5: The chain in words and as a tree, without a page

**Files:**
- Create: `W/lib/chain.ts`, `W/lib/chain.test.ts`
- Modify: `W/lib/relative-time.ts`; export `eventLabel` from a new `W/lib/event-label.ts`, moved out of `history-entry.tsx`

**Interfaces:**
- Consumes: `ChainChange` from `W/api/queries.ts`; `actionText`, `purposeText` from `W/lib/schedule-labels.ts`.
- Produces:

```ts
export type ChainStep = ChainChange['steps'][number]
export type ChainNode = { id: string; change?: ChainChange; step?: ChainStep; followUps: ChainNode[] }
export function toTree(changes: ChainChange[]): ChainNode[]
export function fold(followUps: ChainNode[], opened: string): { shown: ChainNode[]; hidden: number }
export function recordLines(change: ChainChange): { key: string; type: string; name: string | null; events: string }[]
export function stepText(step: ChainStep): string
export function statusText(status: ChainStatus, changes: ChainChange[], overdue: boolean): { tone: 'success' | 'warning' | 'neutral'; title: string; text: string; counts: string }
export function readAgainIn(status: ChainStatus | null, changes: ChainChange[], now: number): number | false
export function gap(from: string, to: string): { text: string; long: boolean }   // long: one hour or more
export function duration(ms: number): string                                    // in relative-time.ts: "1 second", "14 days"
```

- [ ] **Step 1: Write the failing tests** with these values:
  - `toTree`: a change goes under its `causedBy`; follow-ups are ordered changes first, then steps; a change whose parent is not in the list becomes a root; a change whose only entry is `schedule.run_needs_attention` and which has an open run step becomes one node with both `change` and `step`.
  - `fold`: 8 follow-ups → all, `hidden` 0. 19 leaf changes → the first 5, `hidden` 14. The one that leads to `opened`, and any that holds a step that is not over, are shown too, in their place.
  - `recordLines`: `[work_order_ended, work_done, run_planned]` of one record → one line, `Work order ended, Work done`. Only `run_planned` → `Run planned`. Two records → two lines.
  - `statusText`:

| Status | Title | Text |
|---|---|---|
| `waiting`, `nextAt` 2027-01-12, `nextAction` `close_note` | `Waiting until Jan 12, 2027` | `Then: close note.` |
| the same, `overdue` | `Overdue` | `Starts soon.` |
| `waiting` without a date | `Waiting` | `Something is planned that you don't have access to.` |
| `working`, 1 open | `Working` | `1 follow-up has not run yet.` |
| `working` with `nextAt` | `Working` | `1 follow-up is tried again at 2:05 PM.` |
| `paused` | `Paused` | `Nothing starts until the record is resumed.` |
| `needs_attention` from a run | `Needs attention` | `“Close note” did not run. A person has to decide.` |
| `needs_attention` from a handler | `Needs attention` | `A follow-up failed and is not tried again.` |
| `finished` | `Finished` | `Nothing more will follow.` |
| `finished` with a step called off | `Finished` | `The planned step was called off.` |
| `finished` with a step moved | `Finished` | `The planned step continues in another chain.` |

  - `counts`: `3 changes on 2 records, over 14 days`; `1 change on 1 record so far` while something is open; `, 1 you can't see` at the end when there are hidden changes.
  - `readAgainIn`: `false` when no handler step is `working` or `retrying` and the state is not `working`; 2000 for `working`; a retry in 10 s → 10 000; in 1 h → 60 000; one that is due → 2000.
  - `gap`: 1 s → `1 second later`, not long; 14 days and 9 hours → `14 days later`, long.
- [ ] **Step 2: Run them.** `cd src/web && npx vitest run src/lib/chain.test.ts`. Expected: FAIL.
- [ ] **Step 3: Implement**, with ids compared as strings (int64 arrives as `string | number`). For the time in a text use `Intl.DateTimeFormat` through a new `formatTime(iso)` in `app-time.ts` beside `formatMoment`, in the app's zone.
- [ ] **Step 4: Run them again**, and `npm run typecheck && npm run lint`. Expected: PASS and clean.
- [ ] **Step 5: Commit** `feat(web): turn a chain into a tree and words`

### Task 6: Draw the chain

**Files:**
- Create: `W/components/chain-tree.tsx`, `W/components/chain-status.tsx`
- Modify: `W/components/history-chain.tsx`, `W/components/history-panel.tsx`, `W/components/history-entry.tsx` (split out `HistoryDetails({ entry })`: everything of an entry below its heading), `W/api/queries.ts` (`refetchInterval` of `chainOf`)
- Test: `src/web/e2e/history-chain.spec.ts` (new; move the chain tests and their mocks there from `history.spec.ts`)

**Interfaces:**
- Consumes: everything of task 5.
- Produces:

```tsx
export type OpenChain = { correlationId: string; executionId: string }
export function ChainTree(props: { changes: ChainChange[]; opened: string; onShowChain?: (chain: OpenChain) => void })
export function ChainStatusBox(props: { status: ChainStatus; changes: ChainChange[] })
export function HistoryChain(props: { chain: OpenChain; onShowChain: (chain: OpenChain) => void; onBack: () => void })
```

  `HistoryEntry.onShowChain` and `HistoryPanel` pass an `OpenChain` too.

- [ ] **Step 1: Write the failing browser tests** with neutral records (`User`, "bob", run action `send_reminder`):

```
says what a chain waits for, and shows the planned step below its cause
    status: "Waiting until Jan 12, 2027", "Then: send reminder."; row: "Send reminder", badge "Planned", "Now, 9 days to go"
draws a single follow-up straight down and several as branches
    the x of the icon is the same for a parent and its only follow-up, and larger for each of two follow-ups
opens a row with its cause, reason and settings used          aria-expanded; Enter opens it too
marks the change whose chain was opened                        "You opened this", once, in the viewport
shows a change that the user may not see as a placeholder
says what needs attention and why                              one row, the error's text, link "See the rules" for rule.blocked
says that a run is overdue once its date passes                page.clock; no request in between
shows a chain whose opened change is on the next page          50 changes, then "Load more" shows "You opened this"
adds a change that arrives while the chain is open             api.change('User', bob.id); the state changes too
reads a chain again while a handler works, and stops after     page.clock; queried('get_history_chain') grows, then stays
is accessible                                                  expectAccessible in light and dark
fits a phone                                                   375 px: scrollWidth of the dialog is not above its clientWidth
```

- [ ] **Step 2: Run them.** `cd src/web && npx playwright test e2e/history-chain.spec.ts`. Expected: FAIL.
- [ ] **Step 3: Implement `ChainTree`** as nested `<ol>`:
  - A row is a `<button aria-expanded>` with only text in it (`relativeTime` as text, not `<RelativeTime>`, which takes focus of its own). What it opens is beside it, not inside.
  - A single follow-up's `<ol>` has no indent; that of several has `ml-5 pl-3.5`. After three indents inside each other none is added, and the row says `Set off by <record>`.
  - Lines are borders on `aria-hidden` elements: solid for what happened, dashed for a step that is not over. The circle has a lucide icon: person, system, clock, exclamation mark, cross.
  - Badges are `<StatusBadge>`: Working, Trying again, Gave up, Planned or Overdue (`usePassed`), Paused, Needs attention, Called off, Moved, Done.
  - A row that appears after the first render gets `animate-in duration-150 ease-out fade-in slide-in-from-top-1`.
  - The opened row has `bg-accent` and is scrolled into view once, when it first appears.
- [ ] **Step 4: Implement `ChainStatusBox`** (`role="status"`, `usePassed(nextAt)`), and use both in `HistoryChain`. Keep Back while it loads or fails, "No changes of this chain to show." and "Load more". Remove `INDENT` and `depths`.
- [ ] **Step 5: Read again**: `chainOf` gets `refetchInterval: (query) => readAgainIn(…) || refetchInterval(query)`, the second being the app's default from `W/lib/freshness.ts`. Say in a comment why this query may poll: deliveries raise no event.
- [ ] **Step 6: Run** `npx playwright test e2e/history-chain.spec.ts e2e/history.spec.ts e2e/activity.spec.ts`, `npm run typecheck && npm run lint`. Expected: PASS and clean.
- [ ] **Step 7: Look at it.** Take screenshots with Playwright at 375 px and 448 px, in light and dark, of a waiting, a branched and a stuck chain. Compare them with the sketches in the spec: lines meet, nothing is cut off.
- [ ] **Step 8: Commit** `feat(web): draw a chain as a tree that says what comes next`

### Task 7: Chains that lead on, and changes with many follow-ups

**Files:**
- Modify: `W/components/chain-tree.tsx`, `W/components/history-panel.tsx`
- Test: `src/web/e2e/history-chain.spec.ts`

**Interfaces:**
- Consumes: `fold`, `OpenChain`, `ChainStep.endedBy`.

- [ ] **Step 1: Write the failing browser tests**

```
shows a run that was called off, and the chain that did it
    "Called off by tom", badge "Called off"; "Show that chain" asks for endedBy.correlationId and marks endedBy.executionId
goes back one chain at a time, then to the history
    Back → the first chain, with its own "You opened this"; Back → the entries
says who moved a run                    "Moved by alice"; without a user: "Moved by the system"
says that a run had nothing to change   "Nothing had to change", badge "Done"
shows five of many follow-ups           19 follow-ups: 5 rows and "Show 14 more"; pressed: 19 rows, focus on the sixth
keeps the opened change and open steps in sight among many
```

- [ ] **Step 2: Run them.** Expected: FAIL.
- [ ] **Step 3: Implement.** `HistoryPanel` keeps `chains: OpenChain[]`; Back drops the last. `HistoryChain` gets the chain's ids as `key`, so nothing opened carries over. The label of a "Show that chain" button names its step: `Show the chain that called off "Send reminder"`.
- [ ] **Step 4: Run** `npx playwright test e2e/history-chain.spec.ts` and the typecheck. Expected: PASS.
- [ ] **Step 5: Commit** `feat(web): follow a planned step into the chain that ended it`

### Task 8: Documentation and the final check

**Files:**
- Modify: `AGENTS.md` ("The chain" under "Why each change happened"; the exception for polling under "Client cache"), `src/AppTemplate.Api/Mcp/McpInstructions.cs`, `.claude/skills/investigate/SKILL.md`, `docs/superpowers/specs/2026-12-28-history-chain-view-design.md` (status: built)
- Test: `tests/AppTemplate.Api.Tests/Mcp/McpAuthorizationTests.cs`, `tests/AppTemplate.Api.Tests/Features/Housing/Repairs/AutoCloseRepairTests.cs`

- [ ] **Step 1: Write the failing test**: add `[InlineData("status.state")]` to `Instructions_ExplainChangeCauses`.
- [ ] **Step 2: Extend the housing test** `WorkDone_ContractorCompletes_ChainReachesTheClosing`: before the date the chain's `status.state` is `waiting`, `nextAction` is `close_repair` and `nextAt` is `DueAt`; after it `finished`, with 3 changes on 2 records.
- [ ] **Step 3: Write the texts.** The MCP instructions say: `status.state` tells whether the chain is over; `steps` are what is still to come or was called off; `chainChanges` 1 with `chainPlanned` 0 means there is nothing more to see.
- [ ] **Step 4: Check that the example can go**: in a temporary clone of the branch in the scratchpad, run `scripts/remove-example.sh`, then `scripts/verify.sh build` and `cd src/web && npm ci && npm run typecheck`. Expected: `STAGE OK` and clean.
- [ ] **Step 5: Run the full check once.** `scripts/verify.sh`, in the background: it takes longer than ten minutes. Expected: `VERIFY OK`.
- [ ] **Step 6: Commit** `docs: explain the state and the steps of a chain`
