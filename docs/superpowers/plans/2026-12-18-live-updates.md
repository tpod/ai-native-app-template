# Live Updates Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A change committed by any user or agent shows up in every open browser within about a second, limited to what each user may see.

**Architecture:** Every Api instance polls `History` with one small query and passes identity-only hints to its own browsers over Server-Sent Events. One shared rule (`RecordAccess`) decides who may see a record, for the stream, the pipeline, queries and `get_history`. In this plan the browser answers a hint by refetching what is on screen; the precise cache comes in the next plan.

**Tech Stack:** .NET 10 (`TypedResults.ServerSentEvents`, `BackgroundService`), EF Core 10 (Postgres and SQLite), React 19 + TanStack Query 5, `EventSource`, Vitest, xUnit v3 + Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-18-live-updates-design.md` (phase 1 and "Several users in one browser"). It builds on `docs/superpowers/plans/2026-12-18-auth-foundation.md`, called "the auth plan" here.

## Before starting

Checked on 2026-12-20 against `main` at `19cf41f`, where auth and business rules are merged. Every name this plan takes from the auth plan exists unchanged. What the merge changed here:

1. **`check_rules` reads any aggregate, like `get_history`.** It therefore needs the same record check, or it would tell an outsider about a grouped record (Task 2).
2. **The type check is already shared** by both queries in `Features/History/AggregateTypes.cs`. The record check goes beside it. `AggregateReadPermissions` still exists for the stream, which has the model but no action context, and `AggregateTypes` uses it, so the permission is looked up in one place.
3. **The pipeline inspects business rules after `Load` and `Apply`.** The record check runs before that, so a refused caller learns nothing from a rule.
4. **`SessionGate` already starts again when the session's user changes.** `onOtherUser` reloads the page as planned; nothing else is needed.

## Delivery

Commits are cut so that each builds and passes its tests, and the branch can become stacked pull requests at these points:

| PR | Tasks | Useful alone |
|---|---|---|
| 1 | Design and plan documents | yes |
| 2 | 1 and 2: access groups | yes, per-record access works without live updates |
| 3 | 3 and 4: feed and stream | yes, for any SSE client |
| 4 | 5: sessions and local hosts | yes |
| 5 | 6: the browser follows the stream | needs 3 and 4 |
| 6 | 7: docs and skills | needs all |

A task may have several commits. The commit messages below name the last one of each task.

## Decisions that refine the spec

1. **A thin browser client belongs to this plan.** Without it, nothing is visible. On a hint it refetches every active query, as `PreviewConfirmDialog` does today. Query keys, pagination, prefetch, `staleTime: Infinity`, `ExecuteResponse.aggregates` and the session refresh on navigation stay in the cache plan.
2. **`types` is optional.** Left out, the stream carries every type the user may read. The client in this plan leaves it out.
3. **Heartbeats are real events, named `ping`.** They carry the current position, so an idle browser does not replay an ever longer stretch when it reconnects.
4. **A replay that meets an access change becomes `reset` with `clear: true`.** Otherwise a user who lost access while disconnected would keep old data. The same applies when the position is invalid or too old, because the missed rows are unknown.
5. **Pending hints are merged by aggregate, not queued.** More than 1,000 pending aggregates count as an overflow.
6. **Every `IAccessGrouped` entity is mapped by one model convention**, so a configuration cannot forget it.
7. **The deliveries panel keeps its 2 second refresh.** The spec says 5, but the panel already refreshes every 2. It is marked as background traffic.

## Global Constraints

- No new NuGet package. One new npm development dependency: `vitest`.
- Hints hold type, id and version only. Never the event name, payload, user or group.
- `ActionPipeline` stays the only code that saves business state. Nothing in this plan calls `SaveChanges`.
- Provider-neutral code only: `ChangeFeedStore` uses LINQ, and must not compare `DateTimeOffset` in SQL, which SQLite cannot translate.
- Use the injected `TimeProvider` for every delay, timeout and timestamp.
- Settings, section `LiveUpdates`: `WorkerEnabled` true, `PollInterval` 500 ms, `LateCommitWindow` 5 s, `MaxReplayRows` 5000, `MaxStreamLifetime` 15 min, `HeartbeatInterval` 20 s.
- Access groups match `^[a-z_]+:[A-Za-z0-9-]+$` and have at most 100 characters.
- Framework tests never reference the Projects example. `member` and `viewer` hold no `notes.*` permission, so the grouped fixture uses `history.read`, which both hold.
- User ids, aggregate ids and groups are never metric tags, and never logged at Information or above.
- Add migrations only with `scripts/add-migration.sh <Name>`. After a contract change run `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web`, and commit both files.
- Every task ends with `scripts/verify.sh` printing `VERIFY OK` and at least one Conventional Commit. Do not push.

## Review Focus

Inputs the spec implies but does not list as tests, most likely first. Each has a test in the named task.

1. A page opens and its first request is still running when the stream connects. TanStack Query reuses a running first request, so plain invalidation keeps the older answer. Expected: the request is replaced (Task 6).
2. The app shuts down or is redeployed while browsers are connected. Expected: streams end at once, instead of holding shutdown until its timeout (Task 4).
3. A browser returns with a position from a database that was reset since. Expected: `reset`, not silence (Task 4).
4. A role is removed and the user's access cannot be reloaded, because the database is briefly down. Expected: the stream closes; it never continues with the old access (Task 3).
5. The same aggregate changes hundreds of times while a browser is slow. Expected: one hint with the newest version, not an overflow (Task 3).

## File Structure

| Path | Responsibility |
|---|---|
| `src/AppTemplate.Domain/Common/AccessGroup.cs`, `IAccessGrouped.cs` | The group value and the marker for grouped aggregates |
| `src/AppTemplate.Api/Auth/IAccessGroups.cs`, `RecordAccess.cs`, `RecordAccessLoader.cs` | Who belongs to which group, and the one visibility rule |
| `src/AppTemplate.Api/Auth/AggregateReadPermissions.cs` | Aggregate type name to `[ReadPermission]`, shared by `get_history` and the stream |
| `src/AppTemplate.Api/Data/AccessGroupMapping.cs` | Model convention and `VisibleTo` |
| `src/AppTemplate.Api/Data/ChangeFeedStore.cs` | Reads `History` for the feed |
| `src/AppTemplate.Api/Actions/LiveUpdates/` | Cursor, hub, poller, worker, options, endpoint |
| `src/AppTemplate.Api/Actions/Telemetry/LiveUpdateMetrics.cs` | Meters |
| `tests/AppTemplate.Api.Tests/Fixtures/Notes/GroupedNote*.cs` | Opt-in grouped fixture |
| `tests/AppTemplate.Api.Tests/LiveUpdates/` | Feed and stream tests |
| `src/web/src/lib/live-updates.ts`, `src/web/src/lib/background.ts` | Stream client and background marking, without React |
| `src/web/src/components/live-updates.tsx` | Connects the client to the session and the query cache |

---

### Task 1: Access groups and the one visibility rule

**Files:**
- Create: `src/AppTemplate.Domain/Common/AccessGroup.cs`, `src/AppTemplate.Domain/Common/IAccessGrouped.cs`, `src/AppTemplate.Api/Auth/IAccessGroups.cs`, `src/AppTemplate.Api/Auth/RecordAccess.cs`, `src/AppTemplate.Api/Auth/RecordAccessLoader.cs`, `src/AppTemplate.Api/Data/AccessGroupMapping.cs`
- Modify: `src/AppTemplate.Api/Auth/AuthErrors.cs`, `src/AppTemplate.Api/Auth/AuthSetup.cs`, `src/AppTemplate.Api/Data/AppDbContext.cs`, `src/AppTemplate.Api/Actions/ActionContext.cs`, `ActionPipeline.cs`, `Http/ActionErrorResponses.cs`, `src/AppTemplate.Api/Mcp/McpInstructions.cs`, the `- Framework codes:` line in `AGENTS.md`, the regenerated OpenAPI files
- Create: `tests/AppTemplate.Api.Tests/Fixtures/Notes/GroupedNote.cs`, `GroupedNoteFixture.cs`
- Test: create `tests/AppTemplate.Api.Tests/Domain/AccessGroupTests.cs`, `tests/AppTemplate.Api.Tests/Auth/RecordAccessTests.cs`, `tests/AppTemplate.Api.Tests/Actions/GroupedAccessTests.cs`, `tests/AppTemplate.Api.PostgresTests/VisibleToTests.cs`

**Interfaces:**
- Consumes: `CurrentUser`, `CallerIdentity`, `CallerAuthorization.LoadAsync` (auth plan)
- Produces:

```csharp
public sealed record AccessGroup : IValueObject<AccessGroup, string>
{
    public const int MaxLength = 100;
    public static OneOf<AccessGroup, ValidationError> Create(string? raw);   // access_group.malformed
}
public interface IAccessGrouped { AccessGroup AccessGroup { get; } }

public interface IAccessGroups
{
    /// CLR names of aggregate types whose changes can alter anyone's groups.
    IReadOnlySet<string> ChangedBy { get; }
    Task<IReadOnlySet<AccessGroup>> LoadAsync(AppDbContext db, CurrentUser user, CancellationToken ct);
}

/// Groups is null when every group is visible: the system and administrators.
public sealed record RecordAccess(CurrentUser? User, IReadOnlySet<AccessGroup>? Groups)
{
    public static RecordAccess System { get; }
    public bool CanSeeGroup(string? group);                                                  // null group: true
    public bool CanSee(string? readPermission, string? group, string? previousGroup = null);  // permission, and either group
    public bool SameAs(RecordAccess other);                                                  // roles, scopes and groups as sets
}

public sealed class RecordAccessLoader   // scoped
{
    public Task<RecordAccess> ForAsync(CurrentUser user, CancellationToken ct);              // admin: no group query
    public Task<RecordAccess?> LoadAsync(CallerIdentity identity, CancellationToken ct);     // null: no such user
}

public sealed record AuthRecordForbidden(string AggregateType, string AggregateId) : AppError;   // auth.record_forbidden, Forbidden

// ActionContext
public RecordAccess Access { get; internal init; }

public static class AccessGroupMapping
{
    public static void Apply(ModelBuilder modelBuilder);
    public static IQueryable<T> VisibleTo<T>(this IQueryable<T> source, ActionContext ctx) where T : class, IAccessGrouped;
}

// tests
public sealed class GroupedNote : AggregateRoot<NoteId>, IAccessGrouped { /* Text, AccessGroup; Create, Edit, MoveTo, Remove */ }
public sealed class TestAccessGroups : IAccessGroups   // ChangedBy is { "Note" }
{ public void Set(Guid userId, params string[] groups); }
public static class GroupedNoteFixture { public static void Register(IServiceCollection services); }
```

- `auth.record_forbidden`: title "Record not accessible", message "You do not have access to this {AggregateType}.", suggestion "Ask an administrator for access to this record, or choose another one.", details `aggregateType` and `aggregateId`.
- The fixture is opt-in, like `MultiNoteFixtures`, so the tool list and snapshot tests stay unchanged. Its actions all use `Permission = "history.read"`, and the root uses `[ReadPermission("history.read")]`: `fixture_create_grouped_note` (`text`, `group`), `fixture_edit_grouped_note` (`noteId`, `text`), `fixture_move_grouped_note` (`noteId`, `group`), `fixture_delete_grouped_note` (`noteId`), `fixture_list_grouped_notes` (uses `VisibleTo`). Events: `grouped_note.created`, `.edited`, `.moved`, `.deleted`. Its contributor creates the table `GroupedNotes`.

- [ ] **Step 1: Write the failing unit tests**

| Test | Assertion |
|---|---|
| `Create_WellFormed_Succeeds` (theory: `team:42`, `org_unit:a-B-9`) | value unchanged |
| `Create_Malformed_Fails` (theory: null, `""`, `team`, `Team:1`, `team:`, `team:a b`, 101 characters) | code `access_group.malformed` |
| `CanSee_PermissionAndGroup_BothNeeded` (theory) | no permission: false; permission and ungrouped: true; own group: true; other group: false; other group with own previous group: true |
| `CanSee_Admin_SeesEveryGroup`, `CanSee_System_SeesEverything` | true, also for a null permission |
| `SameAs_SameSetsInOtherOrder_IsTrue`, `SameAs_GroupRemoved_IsFalse`, `SameAs_RoleRemoved_IsFalse` | |

- [ ] **Step 2: Write the failing `GroupedAccessTests`.** Two members, `alice` in `team:a` and `bob` in `team:b`; an administrator creates one note per team.

| Test | Assertion |
|---|---|
| `List_Member_ReturnsOnlyOwnGroup`, `List_Admin_ReturnsAll` | |
| `List_DefaultAccessGroups_ReturnsNothingForMember` | without `TestAccessGroups`, the shipped `IAccessGroups` hides grouped records |
| `Preview_OtherGroupsRecord_ReturnsRecordForbidden` | 403 `auth.record_forbidden`; `details.aggregateType` is `GroupedNote` |
| `Execute_MovedAwaySincePreview_ReturnsRecordForbidden` | nothing saved |
| `Preview_MoveOutOfOwnGroup_Succeeds` | the check uses the group before the change |
| `Preview_ReadOnlyLoadOfOtherGroupsRecord_ReturnsRecordForbidden` | a handler that loads a second, forbidden note in `Apply` is refused |
| `Model_GroupedEntity_IsRequiredIndexedAndLimited` | not nullable, max length 100, one index on `AccessGroup` |

- [ ] **Step 3: Run both, expect a compile failure**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~AccessGroupTests|FullyQualifiedName~RecordAccessTests|FullyQualifiedName~GroupedAccessTests"`

- [ ] **Step 4: Implement**

- `AccessGroupMapping.Apply` runs last in `OnModelCreating`, after the contributors, over every entity type assignable to `IAccessGrouped`.
- `VisibleTo` filters with `EF.Property<AccessGroup>(x, nameof(IAccessGrouped.AccessGroup))`, so it does not depend on translating an interface member. Null groups return the source unchanged.
- The pipeline sets `ActionContext.Access` right after authorization, using `ForAsync`, or `System` for the system caller.
- The pipeline checks tracked `IAccessGrouped` roots twice, after `Load` and after `Apply`, because `Apply` can load more. It uses the entry's `OriginalValue` and skips `Added` entries. The check comes before any domain error is returned and before rules are inspected, so a refused caller learns nothing about the record's state.
- `ActionErrorResponses` lists `auth.record_forbidden` on preview and execute, not on queries.
- `AddAppAuth` registers the loader as scoped and the empty `IAccessGroups` with `TryAddSingleton`, so an app can replace it.
- Add to the auth paragraph in `McpInstructions`: "auth.record_forbidden means the user may not access that one record."

- [ ] **Step 5: Run the filter again.** Expected: PASS.

- [ ] **Step 6: Prove the filter on Postgres** in `VisibleToTests`, with a small grouped entity, its `IModelContributor` and its table declared in the test file: `VisibleTo_TwoGroups_TranslatesAndFilters` inserts three rows in three groups, allows two groups, and gets exactly those two rows.

- [ ] **Step 7: Regenerate OpenAPI and the client, then run `scripts/verify.sh`.** Expected: the OpenAPI diff adds only the new code to 403 responses; `VERIFY OK`.

- [ ] **Step 8: Commit** `feat(auth): limit records to access groups`

---

### Task 2: History knows the access group

**Files:**
- Modify: `src/AppTemplate.Api/Data/HistoryEntry.cs`, `HistoryEntryConfiguration.cs`, `src/AppTemplate.Api/Actions/ActionPipeline.cs` (`HistoryRows`), `src/AppTemplate.Api/Features/History/GetHistory.cs` and `AggregateTypes.cs`, `src/AppTemplate.Api/Features/Rules/CheckRules.cs`, the regenerated OpenAPI files
- Create: `src/AppTemplate.Api/Auth/AggregateReadPermissions.cs`
- Create by script: migration `AddHistoryAccessGroups`
- Test: `HistoryRecordingTests.cs`, `HistoryPersistenceTests.cs`, `GetHistoryTests.cs`, `CheckRulesTests.cs`

**Interfaces:**
- Consumes: `IAccessGrouped`, `RecordAccess`, `AuthRecordForbidden`, the grouped fixture (Task 1)
- Produces:

```csharp
// HistoryEntry: last two constructor parameters; nullable columns, max length 100
string? AccessGroup, string? PreviousAccessGroup

public static class AggregateReadPermissions
{
    /// Aggregate root CLR name to its [ReadPermission], null when it has none. Keys ignore case.
    public static IReadOnlyDictionary<string, string?> From(IReadOnlyModel model);
}
```

- [ ] **Step 1: Write the failing tests**

| Test | Assertion |
|---|---|
| `Execute_UngroupedRoot_WritesNullGroups` | both null |
| `Execute_CreateGrouped_WritesGroupOnly` | `team:a`, previous null |
| `Execute_EditGrouped_WritesGroupOnly` | previous null, because the group did not change |
| `Execute_MoveGrouped_WritesBothGroups` | `team:b`, previous `team:a` |
| `Execute_DeleteGrouped_KeepsGroup` | `team:a`, previous null |
| `Query_OtherGroupsRecord_ReturnsRecordForbidden` with `[Covers("get_history", "auth.record_forbidden")]` | bob asks for alice's note |
| `Query_RecordMovedAway_FollowsNewestGroup` | after a move from a to b, alice is refused and bob sees every row, the old ones included |
| `Query_DeletedGroupedRecord_StillChecksGroup` | alice succeeds, bob is refused |
| `Query_OtherGroupWithAfterId_StillRefused` | paging past the newest row does not skip the check |
| `Query_UnknownId_ReturnsEmptyList` | unchanged behaviour |
| `CheckRulesTests.Query_OtherGroupsRecord_ReturnsRecordForbidden` with `[Covers("check_rules", "auth.record_forbidden")]` | bob asks about alice's note |

- [ ] **Step 2: Run them, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~History"`

- [ ] **Step 3: Implement**

- `HistoryRows` reads both values from the root's EF entry. `PreviousAccessGroup` is set only when the entry is `Modified` and the value differs.
- `AggregateTypes.CheckRecord(ctx, type, id)` reads the newest `History` row of the aggregate and checks its group. No row means no check. `get_history` and `check_rules` both call it after `FindReadable`, and both declare `auth.record_forbidden`.

- [ ] **Step 4: Run `scripts/add-migration.sh AddHistoryAccessGroups`.** Expected: two nullable columns per provider, nothing else.

- [ ] **Step 5: Regenerate OpenAPI and the client, then run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 6: Commit** `feat(history): record access groups and check them in get_history`

---

### Task 3: The change feed

Everything except HTTP: reading `History` without losing late commits, and handing each subscription what its user may see.

**Files:**
- Create: `src/AppTemplate.Api/Data/ChangeFeedStore.cs`; in `src/AppTemplate.Api/Actions/LiveUpdates/`: `LiveUpdateOptions.cs`, `ChangeFeedCursor.cs`, `ChangeHub.cs`, `ChangeSubscription.cs`, `ChangeFeedPoller.cs`, `ChangeFeedWorker.cs`, `LiveUpdateServiceCollectionExtensions.cs`; `src/AppTemplate.Api/Actions/Telemetry/LiveUpdateMetrics.cs`
- Modify: `ActionServiceCollectionExtensions.cs` (call `AddLiveUpdates()` after `AddWebhooks()`), `ApiFactory.cs` and `PostgresApiFactory.cs` (`LiveUpdates:WorkerEnabled` is `false`)
- Test: create `tests/AppTemplate.Api.Tests/LiveUpdates/ChangeFeedCursorTests.cs`, `ChangeHubTests.cs`, `ChangeFeedPollerTests.cs`; `tests/AppTemplate.Api.PostgresTests/ChangeFeedTests.cs`

**Interfaces:**
- Consumes: `RecordAccessLoader`, `RecordAccess`, `IAccessGroups.ChangedBy` (Task 1); `AggregateReadPermissions` and the history columns (Task 2)
- Produces:

```csharp
public sealed record ChangeRow(
    long Id, string AggregateType, string AggregateId, int AggregateVersion,
    string? AccessGroup, string? PreviousAccessGroup, DateTimeOffset OccurredAt);

public sealed class ChangeFeedStore   // scoped, AsNoTracking projections
{
    public Task<IReadOnlyList<ChangeRow>> ReadAfterAsync(long afterId, int? limit, CancellationToken ct);   // ascending
    public Task<IReadOnlyList<long>> ReadLatestIdsAsync(int count, CancellationToken ct);                   // ascending
}

internal sealed class ChangeFeedCursor(TimeSpan lateCommitWindow)
{
    public long SafeId { get; }
    public void Start(IReadOnlyList<long> latestIds, DateTimeOffset now);                          // SafeId = first id - 1, or 0
    public IReadOnlyList<ChangeRow> Accept(IReadOnlyList<ChangeRow> rows, DateTimeOffset now);     // only rows not seen before
}

public sealed record ChangeHint(string Type, string Id, int Version);
public enum ResetKind { None, Keep, Clear }
/// No changes and ResetKind.None: a heartbeat.
public sealed record ChangeBatch(IReadOnlyList<ChangeHint> Changes, ResetKind Reset, long Position);

public sealed class ChangeHub   // singleton
{
    public long Position { get; }
    public ChangeSubscription Subscribe(CallerIdentity identity, IReadOnlySet<string>? types);   // disposing unsubscribes
    public IReadOnlyList<ChangeSubscription> AffectedBy(IReadOnlyList<ChangeRow> rows);
    public void Publish(IReadOnlyList<ChangeRow> rows, long position);
}

public sealed class ChangeSubscription : IDisposable
{
    public const int MaxPending = 1000;
    public CallerIdentity Identity { get; }
    public RecordAccess? Access { get; }                                   // null until the first refresh: sees nothing
    public Task<bool> RefreshAccessAsync(CancellationToken ct);            // false: closed
    public bool CanSee(ChangeRow row);                                     // type filter, permission and group
    public ValueTask<ChangeBatch?> ReadAsync(TimeSpan heartbeat, CancellationToken ct);   // null: closed
    public void Close();
}

public sealed class ChangeFeedPoller { public Task PollOnceAsync(CancellationToken ct); }   // singleton
```

- Meters on the actions meter: `live_updates.streams` (up-down counter), `live_updates.hints`, `live_updates.replays`, `live_updates.resets` (tag `reason`: `overflow`, `access_changed`, `position`), `live_updates.lag` (histogram, ms, `OccurredAt` to poll).

- [ ] **Step 1: Write the failing cursor tests**

| Test | Assertion |
|---|---|
| `Accept_SameRowsTwice_ReturnsThemOnce` | second call is empty |
| `Accept_LowerIdAppearsLater_ReturnsIt` | accept 11 at 0 s, then 10 and 11 at 1 s: returns only 10 |
| `SafeId_WithinWindow_DoesNotAdvance` | 11 seen at 0 s; at 4.9 s `SafeId` is still below it |
| `SafeId_AfterWindow_Advances` | at 5 s `SafeId` is 11 |
| `SafeId_LateLowerId_HoldsBackHigherOnes` | 11 at 0 s, 10 at 4 s: at 5 s `SafeId` is below 10; at 9 s it is 11 |
| `Start_ExistingIds_ReturnsOnlyNewAndLateRows` | start with 5, 7, 8: accepting 5 to 9 returns 6 and 9 |
| `Start_EmptyHistory_StartsAtZero` | `SafeId` is 0 |

- [ ] **Step 2: Write the failing hub and poller tests**, with the Note and grouped fixtures. "Reads" means `ReadAsync`.

| Test | Assertion |
|---|---|
| `Poll_CreateChangeDelete_GivesOneHintEach` | type, id and version match |
| `Poll_PreviewOrRefusedExecute_GivesNothing` | heartbeat only |
| `Poll_RowCommittedBeforeStartup_IsNotSent` | |
| `Publish_SameAggregateManyTimes_GivesOneHintWithHighestVersion` (Review Focus 5) | 1,500 rows for one aggregate: one hint, `ResetKind.None` |
| `Publish_MoreThanMaxPending_GivesResetKeep` | 1,001 aggregates: `Keep`, no changes; a later change arrives normally |
| `Publish_TypeNotPermitted_IsNotSent` | a viewer gets no `Note` and no `User` hint |
| `Publish_TypesFilter_SendsOnlyThose` | |
| `Publish_Move_ReachesOldAndNewGroup` | alice, bob: both; carol in neither: nothing |
| `Publish_BeforeFirstRefresh_SendsNothing` | fail closed |
| `Poll_RoleRevoked_GivesResetClearAndStopsHints` | a `member` loses the role through `revoke_role`: `Clear`, then no hint for the next grouped change |
| `Poll_GroupsChangedByNamedType_RefreshesEveryone` | `TestAccessGroups.Set`, then edit a `Note`: `Clear` for the affected user, no reset for the other |
| `Poll_NamedTypeChangedSameAccess_GivesNoReset` | edit a `Note` without changing any group: no reset for anyone |
| `Poll_AccessReloadFails_ClosesSubscription` (Review Focus 4) | `IAccessGroups` throws: `ReadAsync` returns null, and other users' hints still arrive |
| `Read_NoChanges_GivesHeartbeatWithAdvancedPosition` | advance `Factory.Time` by 20 s after the window passed: position is the newest id |
| `Batch_FreshChange_CarriesPositionBelowItsRow` | `Position` is lower than the new row's id |

- [ ] **Step 3: Run them, expect a compile failure**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Api.Tests.LiveUpdates"`

- [ ] **Step 4: Implement**

- The first `PollOnceAsync` reads the latest 1,000 ids and calls `Start`. Every poll then runs in this order: read after `SafeId`; `Accept`; for each subscription in `AffectedBy`, `RefreshAccessAsync`; `Publish` with the new `SafeId`. Publish on every poll, also without rows, because it moves the positions forward.
- `AffectedBy`: subscriptions whose user id equals the id of a `User` row, or all of them when a row's type is in `IAccessGroups.ChangedBy`.
- `RefreshAccessAsync` runs one at a time per subscription (`SemaphoreSlim`), so an older load can never replace a newer one. It opens its own DI scope. A missing user or any exception other than cancellation closes the subscription. If access existed before and `SameAs` is false, it sets a pending `Clear`.
- A pending reset discards pending changes, and `Clear` wins over `Keep`. Pending state and position change under one lock, so a heartbeat can never carry a position past an undelivered hint.
- `ChangeFeedWorker` copies the loop of `OutboxWorker`: idle when `WorkerEnabled` is false, `PollInterval` between polls, log and continue on failure. Log a warning only when polling starts to fail, not on every attempt.

- [ ] **Step 5: Run the filter again.** Expected: PASS.

- [ ] **Step 6: Write and pass the Postgres test** `Poll_LowerIdCommitsLater_IsStillDelivered`: insert a `HistoryEntry` for aggregate type `User` in an open transaction, execute `register_user` over HTTP, poll and read the new user's hint. Commit, poll, and read the hint for the first row. Assert that the first row's id is the lower one. The Postgres tests of this plan use user actions, not Projects, so `skill:remove-example` keeps them.

- [ ] **Step 7: Run `scripts/verify.sh`.** Expected: `VERIFY OK`. `StateChangeTests` must pass unchanged, since the feed only reads.

- [ ] **Step 8: Commit** `feat(live-updates): read committed changes from history on every instance`

---

### Task 4: The stream endpoint

**Files:**
- Create: `src/AppTemplate.Api/Actions/LiveUpdates/ChangeStreamEndpoint.cs`, `ChangeStream.cs`
- Modify: `src/AppTemplate.Api/Auth/CallerAuthorization.cs`, `src/AppTemplate.Api/Program.cs` (`app.MapLiveUpdates()` after `MapAppAuth()`), `tests/AppTemplate.Api.PostgresTests/PostgresTestBase.cs`
- Create: `tests/AppTemplate.Api.Tests/Infrastructure/ChangeStreamClient.cs`
- Test: create `tests/AppTemplate.Api.Tests/LiveUpdates/ChangeStreamTests.cs`; extend `tests/AppTemplate.Api.PostgresTests/ChangeFeedTests.cs`

**Interfaces:**
- Consumes: everything Task 3 produces
- Produces:

```csharp
public static class ChangeStreamEndpoint { public static IEndpointRouteBuilder MapLiveUpdates(this IEndpointRouteBuilder app); }

// CallerAuthorization: the query half of Check, reused by it
public static AppError? CheckReadScope(CurrentUser user);

// tests
public sealed class ChangeStreamClient : IAsyncDisposable
{
    public static Task<ChangeStreamClient> OpenAsync(ApiFactory factory, Guid userId, string query = "", string? lastEventId = null);
    public Task<SseItem<string>> NextAsync();      // fails the test after 10 s of real time
    public Task EndedAsync();                      // completes when the server closes the stream
}
```

The wire format, `GET /api/changes?types=Project,User&after=48211`:

| Event | Data | SSE id |
|---|---|---|
| `hello` | `{"userId":"…"}` | the client's own position if it sent one, else the current position |
| `changes` | `{"changes":[{"type":"Project","id":"…","version":7}]}` | during a replay the client's own position, then the batch's position |
| `reset` | `{"clear":true}` | current position |
| `ping` | `{}` | the batch's position |

- `ChangeStreamClient` must not use `OutputDumpHandler`: that handler buffers the whole response and would never return. Send with `ResponseHeadersRead` and parse with `SseParser`.

- [ ] **Step 1: Write the failing tests**

| Test | Assertion |
|---|---|
| `Get_Anonymous_Returns401` | `auth.required` |
| `Get_WithoutReadScope_ReturnsInsufficientScope` | `requiredScope` is `app.read` |
| `Get_UnknownType_ReturnsValidationFailed` | 422, field `types`, code `changes.unknown_type`; the suggestion lists the known types |
| `Get_TypeInOtherCasing_IsAccepted` | `types=note` delivers `Note` hints |
| `Get_UnreadableType_IsOmittedSilently` | a viewer asks for `User`: 200 and `hello`, and no hint after a role change of someone else |
| `Get_Connected_SendsHelloFirst` | `userId`; content type `text/event-stream`; header `X-Accel-Buffering: no` |
| `Change_ByAnotherUser_ReachesStream` | execute as another user, `PollOnceAsync`, then one `changes` event whose data has exactly `type`, `id`, `version` |
| `Reconnect_WithLastEventId_ReplaysMissed` | hello and the replay carry the client's position; the next live event carries a newer one |
| `Reconnect_HeaderAndAfter_HeaderWins` | |
| `Reconnect_ChangeDuringReplay_IsDeliveredOnceMore` | a change committed after `Subscribe` arrives; duplicates are allowed, a gap is not |
| `Reconnect_TooManyRows_SendsResetClear` | `MaxReplayRows` set to 2, three rows missed |
| `Reconnect_InvalidPosition_SendsResetClear` (theory: `abc`, `-1`, newest id + 1000) | Review Focus 3 |
| `Reconnect_AccessChangedMeanwhile_SendsResetClear` | the user's role was revoked while disconnected |
| `Stream_Heartbeat_SendsPingWithPosition` | advance time by 20 s |
| `Stream_MaxLifetime_Ends` | open after 11 min, ended at 18 min (15 min plus or minus 20 percent) |
| `Stream_RoleRevoked_SendsResetClear` | through `revoke_role` and `PollOnceAsync` |
| `Stream_ClientDisconnects_Unsubscribes` | the hub has no subscription left; no error is logged |
| `Stream_HostStops_EndsAtOnce` (Review Focus 2) | `StopApplication()` ends the stream without advancing time |
| `OpenApi_Document_HasNoChangesPath` | |

Postgres: `Change_OnOneHost_ReachesStreamsOnBoth`. Add `protected PostgresApiFactory CreateSecondHost()` on the same database. Open a stream on each host, execute on the first, poll both, and expect the hint on both.

- [ ] **Step 2: Run them, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ChangeStreamTests"`

- [ ] **Step 3: Implement**

- Before the response starts: `CallerIdentity.From`, `LoadAsync`, `CheckReadScope`, then the `types` check. Errors are normal ProblemDetails.
- Then, in exactly this order: `Subscribe`; `RefreshAccessAsync`; `hello`; replay or reset; loop over `ReadAsync`. Subscribing first means a change is in the replay, in the live batches, or in both.
- Replay: read `MaxReplayRows + 1` rows after the position. More rows than the limit, or any row that would be in `AffectedBy` for this user, means `reset` with `clear: true`. Otherwise filter with `CanSee`, merge by aggregate, and send one `changes` event when anything is left.
- Return `TypedResults.ServerSentEvents` over `IAsyncEnumerable<SseItem<string>>` with the JSON already serialized, because `SseItem.EventId` can only be set on the item.
- End the stream, without an exception, on the first of: request aborted, `ApplicationStopping`, lifetime reached, subscription closed.
- The route uses `RequireAuthorization()` and `ExcludeFromDescription()`, and sets `X-Accel-Buffering: no`.

- [ ] **Step 4: Run the filter again, then the Postgres test.** Expected: PASS.

- [ ] **Step 5: Run `scripts/verify.sh`.** Expected: `VERIFY OK`, with no OpenAPI drift.

- [ ] **Step 6: Commit** `feat(live-updates): stream changes to browsers`

---

### Task 5: Idle sign-out and several local users

**Files:**
- Modify: `src/AppTemplate.Api/Auth/AuthSetup.cs`, `src/AppTemplate.Api/Actions/Http/OriginCheckMiddleware.cs`
- Test: create `tests/AppTemplate.Api.Tests/Auth/Dev/SlidingSessionTests.cs` (on `DevTestBase`, the only host with real cookies); extend `tests/AppTemplate.Api.Tests/Http/OriginCheckTests.cs`

**Interfaces:**
- Consumes: `GET /api/changes` (Task 4), the dev sign-in (auth plan)
- Produces: the request header `X-Background: 1`, constant `AuthSetup.BackgroundHeader`; `OriginCheckMiddleware.IsAllowed(string origin, IEnumerable<string> configured, bool allowLocalhostSubdomains = false)`

- [ ] **Step 1: Write the failing session tests.** Sign in, then advance `Factory.Time` by 5 hours, which is past the half of the 8 hour window where renewal starts.

| Request | Expected |
|---|---|
| `Query_Foreground_RenewsCookie` | a `Set-Cookie` for `app.session`; without it the other tests prove nothing |
| `Query_WithBackgroundHeader_DoesNotRenew` | no `Set-Cookie` |
| `Stream_Open_DoesNotRenew` | no `Set-Cookie` |
| `Session_OnlyBackgroundTraffic_EndsAfterEightHours` | a background query every hour; at 8 h 1 min the next one gets 401 |

- [ ] **Step 2: Write the failing origin tests**

| Origin | Development | Testing |
|---|---|---|
| `http://alice.localhost:5173`, `https://bob.localhost` | passes | 403 |
| `http://alice.localhost.evil.example`, `http://evil-localhost`, `ftp://alice.localhost` | 403 | 403 |

- [ ] **Step 3: Run both classes, expect failures**

Run: `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~SlidingSessionTests|FullyQualifiedName~OriginCheckTests"`

- [ ] **Step 4: Implement**

- `CookieAuthenticationEvents.OnCheckSlidingExpiration` sets `ShouldRenew = false` for the path `/api/changes` or the header value `1`. It never sets it to true.
- The middleware takes `IHostEnvironment` and passes `IsDevelopment()`. The host must end in `.localhost`, ignoring case, with scheme http or https. Update its remarks: the name `.localhost` is reserved for the local machine, so a foreign site cannot use it.

- [ ] **Step 5: Run the filter again, then `scripts/verify.sh`.** Expected: PASS and `VERIFY OK`.

- [ ] **Step 6: Commit** `feat(auth): keep background traffic from extending sessions and allow local test hosts`

---

### Task 6: The browser follows the stream

Read `skill:frontend-feature` first.

**Files:**
- Create: `src/web/src/lib/background.ts`, `src/web/src/lib/live-updates.ts`, `src/web/src/components/live-updates.tsx`
- Modify: `src/web/src/api/actions.ts`, `src/web/src/api/session.ts`, `src/web/src/components/webhook-deliveries-button.tsx`, `src/web/src/main.tsx` (inside `<SessionGate>`), `src/web/package.json`, `package-lock.json`, `scripts/verify.sh` (`web` stage)
- Test: create `src/web/src/lib/background.test.ts`, `src/web/src/lib/live-updates.test.ts`

**Interfaces:**
- Consumes: the wire format (Task 4), `X-Background` (Task 5), `useSession`, `fetchSession` (auth plan)
- Produces:

```ts
// lib/background.ts
export function runInBackground<T>(start: () => T): T      // marks requests started synchronously inside it
export function isBackground(): boolean
export async function refetchInBackground(client: QueryClient, options?: { clear?: boolean }): Promise<void>

// lib/live-updates.ts
export type LiveUpdates = {
  userId: string
  onChange: () => void
  onReset: (clear: boolean) => void
  onOtherUser: () => void
  hasSession: () => Promise<boolean>
  open?: (url: string) => EventSource      // replaced in tests
}
export function startLiveUpdates(options: LiveUpdates): () => void      // returns stop

// api/actions.ts
export function runQuery<N extends QueryName>(name: N, input: QueryInput<N>, options?: { background?: boolean })
```

- [ ] **Step 1: Add Vitest.** Run `npm install -D vitest` in `src/web`, add `"test": "vitest run"`, and add `npm run test` after `npm run lint` in the `web` stage. The tests run in Vitest's default Node environment; no DOM library is needed.

- [ ] **Step 2: Write the failing `background.test.ts`**, with a real `QueryClient` and `QueryObserver`

| Test | Assertion |
|---|---|
| `refetch marks the request as background` | `isBackground()` read at the start of the `queryFn` is true on the refetch and false on the first fetch |
| `refetch replaces a running first request` (Review Focus 1) | the first fetch is still pending and later resolves to `old`; after `refetchInBackground` the data is `new` and stays `new` |
| `refetch leaves previews alone` | a query keyed `['preview', …]` is not called again |
| `clear drops queries that are not on screen` | an inactive query is gone, an active one is refetched |

- [ ] **Step 3: Write the failing `live-updates.test.ts`**, with fake timers and a fake `EventSource`

| Test | Assertion |
|---|---|
| `first hello calls onChange once` | covers changes made before the stream was ready |
| `hello after a reconnect does not call onChange` | the server replays instead |
| `hello for another user calls onOtherUser` | and nothing else |
| `several changes within the delay call onChange once` | three events, at most 500 ms, one call |
| `reset passes clear` | `true` and `false`, without delay |
| `a closed stream without a session stops` | `readyState` 2, `hasSession` false: no new connection |
| `a closed stream with a session reopens with growing delays` | 1 s, 2 s, 4 s, up to 30 s; back to 1 s after a `hello` |
| `reopening sends the last position` | `after` equals the last event's id, also when that was a `ping` |
| `a stream the browser is reconnecting is left alone` | `readyState` 0: no second connection |
| `stop closes the stream and cancels timers` | |

- [ ] **Step 4: Run `npm run test`, expect failures.**

- [ ] **Step 5: Implement**

- `refetchInBackground` first awaits `cancelQueries`, then calls `invalidateQueries` inside `runInBackground`, both leaving out keys that start with `preview`. Cancelling is needed because TanStack Query reuses a running first request instead of starting a new one. With `clear`, it removes inactive queries before that.
- `post()` in `actions.ts` and `fetchSession()` read `isBackground()` before their first `await` and then send `X-Background: 1`. `runQuery` also sends it for `background: true`, which the deliveries panel uses.
- The URL is `/api/changes`, with the same base as `client.ts`.
- `<LiveUpdates>` renders nothing. It starts the client for the session's user in an effect. `onOtherUser` is `window.location.reload()`. `hasSession` calls `fetchSession`, and redirects to sign-in when there is no user.
- `PreviewConfirmDialog` stays as it is. Its own refetch and the echoed hint mean two refetches after your own change until the cache plan replaces both.

- [ ] **Step 6: Run `npm run test && npm run typecheck && npm run lint && npm run build` in `src/web`.** Expected: exit 0.

- [ ] **Step 7: Check in the running app** (AppHost, then the Vite port)

1. Open `http://alice.localhost:<port>` and `http://bob.localhost:<port>` in two tabs of one browser, and sign in as `alice` and `bob`. Both stay signed in as themselves after a reload.
2. Alice renames a project. Bob's list changes without any action, within about a second.
3. An agent changes a project through `/mcp`. Both tabs follow.
4. An administrator removes Bob's roles. Bob's tab shows the "no access yet" text.
5. Sign out as Alice. Bob stays signed in.
6. Restart the Api. Both tabs reconnect and show a change made after the restart.

Record the result of each in the commit body. If no browser is available, say so; do not claim the check.

- [ ] **Step 8: Run `scripts/verify.sh`, then commit** `feat(web): update open pages when data changes`

---

### Task 7: Docs, skills and the example-free template

**Files:**
- Modify: `AGENTS.md`, and `SKILL.md` in `.claude/skills/` for `add-aggregate`, `add-action`, `ef-core`, `tdd`, `frontend-feature`, `investigate`, `remove-example`
- Modify: the status line of the spec, to "phase 1 implemented"

- [ ] **Step 1: Update `AGENTS.md`**

- New section "Live updates" after "History": the feed, hints without data, positions and replay, the late-commit limit, the settings, `PollOnceAsync` in tests, and "never use an outbox subscriber to reach browsers; one instance gets each event".
- Auth section: access groups, `IAccessGroups` (empty by default, so grouped records are hidden from everyone but administrators), `VisibleTo`, `auth.record_forbidden`, `X-Background`.
- Golden rule 5: name `/api/changes` as framework code, like `/mcp`. Architecture map: `Actions/LiveUpdates/`.
- Security and hosting: HTTP/2 over TLS for the 6 connection limit, no proxy buffering, one shared preview signing key and shared data protection keys across instances, `*.localhost` origins in Development only, and how to use several users in one browser.
- Commands: `npm run test` in `src/web`, also in the description of the `web` stage.

- [ ] **Step 2: Update the skills**

- `add-aggregate`: decide between per-type and per-record access. For per-record: implement `IAccessGrouped`, set the group in the factory, add a domain method that moves the record, and provide `IAccessGroups` with the aggregate type that holds memberships in `ChangedBy`.
- `add-action`: a query over a grouped aggregate uses `VisibleTo(ctx)` and gets a test with a user outside the group. `ef-core`: the column comes from the convention; do not map it.
- `tdd`: `GroupedNoteFixture`, `ChangeStreamClient`. `frontend-feature`: pages update by themselves; pass `background: true` for timed refetches. `investigate`: a page that does not update, in this order: the `/api/changes` request, the `History` row, its `AccessGroup`, `live_updates.lag`.
- `remove-example`: keep every file of this plan. Check its list of kept web files and the `main.tsx` example.

- [ ] **Step 3: Prove the template still works without the example**

Commit Steps 1 and 2 as `docs: describe live updates and access groups`. Then clone the branch into the scratchpad with `git clone`, follow `remove-example` exactly in the clone, and run `scripts/verify.sh` there. Expected: `VERIFY OK`. `ChangeFeedTests.cs` and `VisibleToTests.cs` must still be there and pass, because they do not use Projects. Fix a wrong step in this branch and repeat it.

- [ ] **Step 4: Run `scripts/verify.sh`.** Expected: `VERIFY OK`.

- [ ] **Step 5: Commit** any fixes from Step 3 as `docs(skills): keep remove-example working with live updates`
