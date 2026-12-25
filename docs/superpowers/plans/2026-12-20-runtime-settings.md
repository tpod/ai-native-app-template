# Runtime Settings Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Named business values, declared once in code, that people and agents change while the app runs, through preview → confirm → execute, with a start date, history, levels and rule-set limits.

**Architecture:** A `Setting<T>` declaration in the Domain; one `SettingRecord` aggregate per (setting, level, scope) holding dated entries; a `SettingReader` on `ActionContext` that resolves the value in force; generic actions and queries in `Features/Settings`; business rules render their statement from the values they used. The default is seeded into the database at startup.

**Tech Stack:** .NET 10, EF Core 10 (Npgsql 10.0.4 + SQLite for tests), FluentValidation, OneOf, xUnit v3 + Shouldly, React + TanStack + shadcn/ui.

**Spec:** `docs/superpowers/specs/2026-12-20-runtime-settings-design.md` (read it first; this plan does not repeat its reasons).

## Global Constraints

- Golden rules in `AGENTS.md` hold. In particular: OneOf only, validation never throws, every state change through an action, every aggregate root has `[ReadPermission]`, every action has `Permission` and a `{ActionClass}Tests` with `[Covers]` for happy path, each error code and stale.
- `AppTemplate.Domain` references only OneOf.
- Setting names match `^[a-z_]+\.[a-z_]+$`, are unique and never renamed.
- Value types: `T : struct, IComparable<T>, IParsable<T>, IFormattable`. Shipped and tested: `int`, `decimal`, `TimeSpan`, `TimeOnly`. Values are stored and sent as invariant-culture text.
- Levels: `standard` (built in) and `project` (example). `ScopeId` is `Guid.Empty` for standard, never null.
- Start: `startsOn` is a date in `Settings:TimeZone` (IANA id, default `UTC`), meaning midnight there, and must be after today in that zone; null means "when saved".
- Permissions: `settings.manage` (admin only), `settings.read` (added to `member` and `viewer`).
- Error codes (exact): `setting.not_found`, `setting.level_not_allowed`, `setting.scope_not_found`, `setting.out_of_range`, `setting.starts_in_past`, `setting.entry_not_found`, `setting.entry_started`. Warning codes: `setting.unchanged`, `setting.change_planned`. Field code: `setting.value_invalid`.
- Events (exact, version 1, none `IWebhookEvent`): `setting.value_scheduled`, `setting.value_reset`, `setting.change_withdrawn`, `setting.seeded`.
- No provider-specific SQL; entries are resolved in memory.
- One migration for both providers: `scripts/add-migration.sh AddSettings`.
- Commit after each task; Conventional Commits with the session's attribution trailer.
- While working, use the stage from AGENTS.md "Which verify to run" (`build`, `api`, `db`, `web`, `e2e`). Before claiming done: `scripts/verify.sh` prints `VERIFY OK`.
- Rebased on `main` at 14416fe (2026-12-23): access groups are a set (#30), server-side lists (#36), live updates and `list_activity` (#26, #43), cheaper test hosts from a migrated template database (#35), and the new web components (#32–#45). The tasks below already account for them.

## Review Focus

1. **A date near midnight across zones.** At 2026-03-09 23:30 UTC with `Settings:TimeZone = Europe/Stockholm` it is already 10 March there, so `startsOn: 2026-03-10` is refused and `2026-03-11` is accepted. Test in Task 5.
2. **Values written the local way.** `"7,5"`, `" 10 "`, `"10 tasks"`, `"1e3"` are refused with `setting.value_invalid` and the expected format in the suggestion; `"7.5"` is accepted for a decimal. Test in Task 5.
3. **Entries that start at the same moment, or are withdrawn.** Two entries with the same start: the later `RecordedAt` wins; withdrawing the newer one brings back the older one. Test in Task 2.
4. **A misconfigured time zone.** `Settings:TimeZone = Mars/Base` stops startup with a message naming the setting. Test in Task 4.
5. **Seeding against a database that is not ready.** The seeder retries, logs each failure, and `/health` reports unhealthy until every declared setting is stored; reads in the meantime return the declared default with `IsDefault`. Test in Task 7.

---

### Task 1: Setting declarations

**Files:**
- Create: `src/AppTemplate.Domain/Common/Settings/ISetting.cs`, `Setting.cs`, `SettingBound.cs`, `SettingLevel.cs`, `SettingValue.cs`, `ISettingValue.cs`
- Create: `tests/AppTemplate.Architecture.Tests/SettingTests.cs`
- Modify: `tests/AppTemplate.Architecture.Tests/GuardConditions.cs` (add `DomainHasSettings`, `NoSettingReason`, like the rule guards)
- Test: `tests/AppTemplate.Api.Tests/Domain/SettingTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record SettingLevel(string Name)` with `static SettingLevel Standard { get; } = new("standard")`.
  - `public sealed class SettingBound<T>` with `T Value`, `BusinessRule? SetBy`, `string? Reason`; factories `static class SettingBound { SettingBound<T> Of<T>(T value, BusinessRule rule); SettingBound<T> Of<T>(T value, string reason); }`.
  - `public interface ISetting { string Name; string Label; string Description; string Unit; string Owner; string TypeName; IReadOnlyList<SettingLevel> Levels; string DefaultText; string? MinText; string? MaxText; BusinessRule? MinSetBy; BusinessRule? MaxSetBy; string? MinReason; string? MaxReason; OneOf<string, ValidationError> Normalize(string raw); }` (`Normalize` parses invariant text, checks the range and returns the canonical text).
  - `public sealed class Setting<T> : ISetting` with `required` init props `Name, Label, Description, Unit, Owner, T Default`, optional `SettingBound<T>? Min, Max`, `IReadOnlyList<SettingLevel> Levels = []` (standard is implied, never listed); methods `string Format(T value)`, `OneOf<T, ValidationError> Parse(string raw)` (no trimming, `CultureInfo.InvariantCulture`, `NumberStyles` integer/`Number` without thousands, `TimeSpan` format `c`, `TimeOnly` format `HH:mm`), `(T Value, bool Clamped) Clamp(T value)`, `bool InRange(T value)`.
  - `public interface ISettingValue { string Name; string Text; string Unit; string Level; Guid? ScopeId; Guid? EntryId; DateTimeOffset? StartsAt; bool IsDefault; bool Clamped; }` and `public sealed record SettingValue<T>(Setting<T> Setting, T Value, string Level, Guid? ScopeId, Guid? EntryId, DateTimeOffset? StartsAt, bool IsDefault, bool Clamped) : ISettingValue` (`Text` = `Setting.Format(Value)`).
  - `static IReadOnlyList<ISetting> SettingDeclarations.In(Assembly)`: every `public static readonly` field of a type implementing `ISetting`, in name order.

- [ ] **Step 1: Write failing domain tests** in `SettingTests`:
  - `Parse_InvariantDecimal_Accepts` (`"7.5"` → `7.5m`), `Parse_LocalOrPaddedText_Refuses` (theory: `"7,5"`, `" 10 "`, `"10 tasks"`, `"1e3"`, `""` → `ValidationError` with code `setting.value_invalid` and a suggestion containing the expected format, e.g. `"a whole number such as 10"`).
  - `Format_ThenParse_RoundTrips` for each shipped type (`10`, `7.5m`, `TimeSpan.FromDays(3)` → `"3.00:00:00"`, `new TimeOnly(17,0)` → `"17:00"`).
  - `Clamp_AboveMax_ReturnsMaxAndClamped`, `Clamp_InRange_ReturnsSameAndNotClamped`.
  - `Normalize_OutOfRange_ReturnsOutOfRangeError` (code `setting.out_of_range`; the message names min and max).
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Domain.SettingTests"` → fails to compile.
- [ ] **Step 3: Implement** the types above. Range errors from `Normalize` are `ValidationError` here; Task 5 maps them to the action error.
- [ ] **Step 4:** Same command → PASS.
- [ ] **Step 5: Architecture tests** in `SettingTests` (guarded by `DomainHasSettings`, assert the list is non-empty first): `SettingNames_AreUniqueAndWellFormed`; `SettingDefaults_AreInsideRangeAndRoundTrip`; `SettingLevels_DoNotListStandard`. Run `dotnet test --project tests/AppTemplate.Architecture.Tests` → PASS (skipped until Task 10 adds a setting; check the skip reason prints).
- [ ] **Step 6: Commit** `feat(settings): declare typed settings with ranges`.

### Task 2: The SettingRecord aggregate and resolution

**Files:**
- Create: `src/AppTemplate.Domain/Settings/SettingRecord.cs`, `SettingRecordId.cs`, `SettingEntry.cs`, `SettingEntryId.cs`, `SettingEvents.cs`, `SettingErrors.cs`, `SettingResolver.cs`
- Create: `src/AppTemplate.Domain/Common/ICommitStamped.cs`
- Test: `tests/AppTemplate.Api.Tests/Domain/SettingRecordTests.cs`, `SettingResolverTests.cs`

**Interfaces:**
- Consumes: Task 1 types.
- Produces:
  - `public interface ICommitStamped { DateTimeOffset? RecordedAt { get; } void StampCommit(DateTimeOffset at); }` — the pipeline calls `StampCommit` on added entities after the change-set hash (Task 3).
  - `[ReadPermission("settings.read")] public sealed class SettingRecord : AggregateRoot<SettingRecordId>` with `string Name`, `string Level`, `Guid ScopeId`, `IReadOnlyList<SettingEntry> Entries`. **Not** `IAccessGrouped`: a grouped record with no groups is visible to administrators only, but a standard value must be readable by everyone with `settings.read`, and the project level's groups (if an app groups projects) belong to the project, not to a copy kept on the setting. Visibility goes through the scope instead (Task 4). This departs from spec §3's access-group bullet; the spec is corrected in Task 13.
  - `static SettingRecord Create(SettingRecordId id, string name, string level, Guid scopeId)` (raises nothing; the first entry's event covers it).
  - `OneOf<Success, SettingStartsInPast> Schedule(SettingEntryId entryId, string? valueText, DateTimeOffset? startsAt, DateTimeOffset now)` — `valueText` null = reset; raises `SettingValueScheduled` or `SettingValueReset`; refuses `startsAt <= now`.
  - `OneOf<Success, SettingEntryNotFound, SettingEntryStarted> Withdraw(SettingEntryId entryId, DateTimeOffset now)` — sets `WithdrawnAt`, raises `SettingChangeWithdrawn`.
  - `OneOf<Success> Seed(SettingEntryId entryId, string valueText)` — raises `SettingSeeded`.
  - `IReadOnlyList<SettingEntry> PlannedAfter(DateTimeOffset start)` — not withdrawn entries with a fixed start later than `start`.
  - `SettingEntry : Entity<SettingEntryId>, ICommitStamped` with `string? Value`, `DateTimeOffset? StartsAt`, `DateTimeOffset? RecordedAt`, `DateTimeOffset? WithdrawnAt`, `DateTimeOffset? EffectiveStart => StartsAt ?? RecordedAt`.
  - Events: `[Event("setting.value_scheduled",1)] SettingValueScheduled(Guid RecordId, string Name, string Level, Guid ScopeId, Guid EntryId, string Value, DateTimeOffset? StartsAt)`; `setting.value_reset` (same minus `Value`); `setting.change_withdrawn(Guid RecordId, string Name, Guid EntryId)`; `setting.seeded(Guid RecordId, string Name, Guid EntryId, string Value)`.
  - Errors (`ErrorKind`): `SettingStartsInPast` (Validation), `SettingEntryNotFound` (NotFound), `SettingEntryStarted` (Conflict, suggestion: "Schedule a new value with change_setting instead."). The Api-side errors come in Task 5.
  - `static class SettingResolver { SettingValue<T> Resolve<T>(Setting<T> setting, IReadOnlyList<SettingRecord> mostSpecificFirst, DateTimeOffset at); }` — the algorithm of spec §4 steps 1–4: per record, the not-withdrawn entry with the latest `EffectiveStart <= at` (tie → latest `RecordedAt`); a value wins; a reset or nothing falls through; after the last record, the declared default with `IsDefault = true`; out of range → `Clamp`. An unparseable stored value throws `InvalidOperationException` naming setting and entry.

- [ ] **Step 1: Write failing tests:**
  - `Schedule_StartInPast_ReturnsStartsInPast`; `Schedule_Now_RaisesScheduledWithNullStart`.
  - `Withdraw_StartedEntry_ReturnsEntryStarted`; `Withdraw_PlannedEntry_SetsWithdrawnAndRaises`.
  - Resolver: `Resolve_LatestStartWins`, `Resolve_SameStart_LaterRecordedAtWins`, `Resolve_NewerWithdrawn_OlderApplies` (Review Focus 3), `Resolve_ProjectResetFallsToStandard`, `Resolve_NothingStored_ReturnsDefaultFlagged`, `Resolve_StoredAboveMax_ReturnsMaxClamped`, `Resolve_AtBeforeFirstEntry_ReturnsDefaultFlagged`, `Resolve_PlannedEntryNotYetStarted_Ignored`, `Resolve_UnparseableValue_Throws`.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Domain.Setting"` → fails.
- [ ] **Step 3: Implement.** In domain tests, call `StampCommit` by hand to simulate the commit.
- [ ] **Step 4:** Same command → PASS.
- [ ] **Step 5: Commit** `feat(settings): add the setting record and resolution`.

### Task 3: Commit-time stamp in the pipeline, EF mapping, migration

**Files:**
- Modify: `src/AppTemplate.Api/Actions/Preview/ChangeSetReader.cs` (skip `RecordedAt` on `ICommitStamped` entries, as it skips `Version`)
- Modify: `src/AppTemplate.Api/Actions/ActionPipeline.cs` (after the version bump, before history rows: `StampCommit(occurredAt)` on every `Added` `ICommitStamped` entry; take `occurredAt` once, before the `if (changes.Count > 0 || events.Count > 0)` block, and reuse it for history. Leave the `historyRows` → `aggregates` code of the execute response as it is)
- Create: `src/AppTemplate.Api/Data/SettingRecordConfiguration.cs`; Modify: `AppDbContext.cs` (`DbSet<SettingRecord> SettingRecords`)
- Create: migrations via `scripts/add-migration.sh AddSettings`
- Test: `tests/AppTemplate.Api.Tests/Fixtures/Notes/` (add a stamped child), `tests/AppTemplate.Api.Tests/Actions/CommitStampTests.cs`

**Interfaces:**
- Consumes: `ICommitStamped`, `SettingRecord` (Task 2).
- Produces: table `SettingRecords` (unique index `(Name, Level, ScopeId)`), `SettingEntries` (FK to record, cascade).

- [ ] **Step 1: Fixture.** Framework tests may not use settings, so give the Note fixture a stamped child: `NoteComment : Entity<…>, ICommitStamped` added by a new `fixture_comment_note` action (follow `NoteFixture.Register`, add the EF mapping to the fixture's model contributor).
- [ ] **Step 2: Failing tests** in `CommitStampTests`: `Execute_ClockMovedSincePreview_StillMatchesAndStampsCommitTime` (preview at T, `Factory.Time.Advance(2 min)`, execute succeeds; stored `RecordedAt == T+2min`); `Preview_StampedEntity_ShowsNoRecordedAtChange` (the preview's `changes` has no `recordedAt` field).
- [ ] **Step 3:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~CommitStampTests"` → FAIL (`changes_differ` or missing field).
- [ ] **Step 4: Implement** the reader and pipeline change, the configuration and `DbSet`; run `scripts/add-migration.sh AddSettings`.
- [ ] **Step 5:** Same filter → PASS; `dotnet test --project tests/AppTemplate.Architecture.Tests --filter "FullyQualifiedName~ProviderModelTests"` → PASS.
- [ ] **Step 6: Commit** `feat(settings): stamp commit time and map setting records`.

### Task 4: Reading settings in actions

**Files:**
- Create: `src/AppTemplate.Api/Settings/SettingReader.cs`, `SettingCatalog.cs`, `SettingLevelScopes.cs`, `SettingsOptions.cs`, `SettingsServiceCollectionExtensions.cs`
- Modify: `src/AppTemplate.Api/Actions/ActionContext.cs` (add `Settings`, `SettingsUsed`), `ActionPipeline.cs` (construct the reader per call), `Program.cs` (`builder.Services.AddSettings()`), `appsettings.json` (`"Settings": { "TimeZone": "UTC" }`)
- Test: `tests/AppTemplate.Api.Tests/Settings/SettingReaderTests.cs`, `SettingsStartupTests.cs`

**Interfaces:**
- Consumes: Tasks 1–3.
- Produces:
  - `SettingsOptions { string TimeZone = "UTC"; }` validated on start: an unknown id fails with a message containing `Settings:TimeZone` (Review Focus 4). Exposes `TimeZoneInfo Zone`.
  - `SettingCatalogOptions { List<Assembly> Assemblies = [Domain assembly]; List<Type> Types = []; }` (mirrors `ActionRegistryOptions`); `SettingCatalog` (singleton): `IReadOnlyList<ISetting> All`, `ISetting? Find(string name)`. Tests add a test-assembly holder type `TestSettings` through `Types`, never by scanning the test assembly.
  - `ISettingLevelScope { SettingLevel Level; Task<bool> IsVisible(Guid scopeId, ActionContext ctx); }` registered with `services.AddSettingLevel<TScope>()`; `SettingLevelScopes.Find(string level)`. Doc comment: "Answer false both for a missing scope and for one the caller may not see (filter a grouped scope with `.VisibleTo(ctx)`; see `skill:add-access-groups`), so the error reveals nothing." Every setting action and query that takes a scope calls it; `SettingScopeNotFound` (`setting.scope_not_found`, NotFound) is the single answer for false.
  - `public sealed class SettingReader` with `Task<SettingValue<T>> Get<T>(Setting<T> setting, SettingScope? scope = null, DateTimeOffset? at = null)` where `public sealed record SettingScope(SettingLevel Level, Guid Id)`. Reads untracked (`AsNoTracking`), memoises per call, appends each result to `ctx.SettingsUsed`.
  - `ActionContext.Settings` (`SettingReader`), `ActionContext.SettingsUsed` (`IReadOnlyList<ISettingValue>`). `EntryId` is the stable id of the value used, which the history-causes design asks for; it is null only for a declared default read before the seed committed (`IsDefault`), and the doc comment says so.
  - `SettingDates.StartOf(DateOnly day, TimeZoneInfo zone) -> DateTimeOffset` and `SettingDates.Today(DateTimeOffset now, TimeZoneInfo zone) -> DateOnly`.

- [ ] **Step 1: Failing tests.** Declare `tests/AppTemplate.Api.Tests/Settings/TestSettings.cs` (`Limit`: `Setting<int>`, default 10, range 1–50, levels `[TestSettings.Scope]`; `Window`: `Setting<TimeSpan>`), register it through `SettingCatalogOptions.Types` and a test `ISettingLevelScope` that accepts a fixed set of ids. Insert records with a helper `Factory.InsertSettingRecord(name, level, scopeId, params (string? value, DateTimeOffset start)[] entries)` added to `ApiFactory`:
  - `Get_NoRecord_ReturnsDefaultFlagged`; `Get_ProjectScopeOverStandard_ReturnsProjectLevel`; `Get_RecordsUsed_AppendsToSettingsUsed`; `Get_ReadsUntracked_TrackerStaysEmpty`.
  - `SettingsStartupTests.Start_UnknownTimeZone_FailsNamingSetting` (`HostSettings["Settings:TimeZone"] = "Mars/Base"`; building the host throws with `"Settings:TimeZone"` in the message).
  - `SettingDates`: `Today_2330UtcInStockholm_IsNextDay`; `StartOf_SummerDayInStockholm_IsPreviousDay2200Utc`.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Settings."` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Same filter → PASS.
- [ ] **Step 5: Commit** `feat(settings): read settings in actions`.

### Task 5: `change_setting`

**Files:**
- Create: `src/AppTemplate.Api/Features/Settings/ChangeSetting.cs`, `SettingValidators.cs`, `SettingApiErrors.cs`, `SettingLookup.cs`, `ISettingImpact.cs`
- Test: `tests/AppTemplate.Api.Tests/Features/Settings/ChangeSettingTests.cs`, `SettingTestBase.cs`

**Interfaces:**
- Consumes: Tasks 2, 4.
- Produces:
  - `public sealed record ChangeSettingInput(string Name, string Value, string? Level = null, Guid? ScopeId = null, DateOnly? StartsOn = null)`.
  - `[Action("change_setting", "<agent-facing description: what a setting is, that startsOn is a day in the app's time zone, that planned changes stay and are warned about, and that list_settings shows names, ranges and levels>", Permission = "settings.manage")] public sealed class ChangeSetting : IMutation<ChangeSettingInput, SettingRecord>`.
  - `Load` errors: `SettingNotFound`, `SettingLevelNotAllowed`, `SettingScopeNotFound`. `Apply` errors: `ValidationFailed`, `SettingOutOfRange`, `SettingStartsInPast`.
  - `SettingLookup.FindOrCreate(ISetting, SettingScope, ActionContext) -> Task<SettingRecord>` (tracked; creates with `ctx.NewId()`).
  - `SettingOutOfRange` details: `{ min, max, minSetBy: { id, statement }?, maxSetBy: … }`; suggestion "Choose a value from {min} to {max} {unit}."
  - `ISettingImpact { string SettingName; Task<string?> Describe(string currentText, string proposedText, SettingScope scope, ActionContext ctx); }`, registered with `services.AddSettingImpact<T>()`. `ChangeSetting.Load` calls it and keeps the sentence in a field; `Summarize` appends it. The summary is not bound by the token.
  - `Summarize`: `"Set '{Label}' to {value} {unit} for {level description}, from {now | yyyy-MM-dd}."` plus the impact sentence.
  - Warnings: `setting.unchanged` when the same record already has that value at that start (no change, no event); `setting.change_planned` per planned entry later than the new start: `"{value} {unit} is planned from {yyyy-MM-dd HH:mm zone} and will replace this value."`

- [ ] **Step 1: Failing tests** in `ChangeSettingTests` (`SettingTestBase` derives `ProjectTestBase`-style, `includeFixtures: false`, and registers `TestSettings` from Task 4 through `SettingCatalogOptions.Types`; Task 10 moves the tests that read better with the example to `project.open_task_limit`):
  - `[Covers(HappyPath)] PreviewAndExecute_NewValueNow_StoresAndHistoryShowsIt` (execute after the clock moves 2 min still succeeds; `get_history` shows `setting.value_scheduled`).
  - `[Covers("setting.not_found")]`, `[Covers("setting.level_not_allowed")]`, `[Covers("setting.scope_not_found")]` (the test scope answers `IsVisible = false`).
  - `[Covers("setting.out_of_range")] Preview_AboveRuleSetMax_NamesTheRule` (details `maxSetBy.id`).
  - `[Covers("setting.starts_in_past")] Execute_StartsOnTodayInZone_Refused` and `Preview_StartsOnTomorrowInZone_Accepted`, with clock 2026-03-09 23:30 UTC and `Settings:TimeZone = Europe/Stockholm`: `2026-03-10` refused, `2026-03-11` accepted (Review Focus 1). The past check is in the domain against the execute's clock, so a date valid at preview that is past at execute gives `preview.stale` with `details.cause.code = setting.starts_in_past`.
  - `[Covers("validation.failed")] Preview_LocalFormat_RefusedWithFormatSuggestion` (theory over Review Focus 2 values; field `value`, code `setting.value_invalid`).
  - `[Covers(Stale)] Execute_ChangedByOtherSincePreview_ReturnsStale` (`version_changed`).
  - `Preview_SameValueSameRecord_WarnsUnchanged`; `Preview_PinProjectToStandardValue_IsARealChange`.
  - `Preview_PlannedLaterEntry_WarnsChangePlanned` (planned 8 from a future day, then "12 now": warning text contains `8 tasks is planned from`); `Execute_PlanAddedSincePreview_ReturnsStaleChangesDiffer`.
  - `Execute_ConcurrentFirstChange_ReturnsStaleConcurrentWrite` (use `BeforeNextSave` to insert the same record).
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ChangeSettingTests"` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Same filter → PASS; `dotnet test --project tests/AppTemplate.Architecture.Tests` → PASS (coverage, error codes, events).
- [ ] **Step 5: Commit** `feat(settings): change a setting through an action`.

### Task 6: `reset_setting` and `withdraw_setting_change`

**Files:**
- Create: `src/AppTemplate.Api/Features/Settings/ResetSetting.cs`, `WithdrawSettingChange.cs`; Modify: `SettingValidators.cs`
- Test: `ResetSettingTests.cs`, `WithdrawSettingChangeTests.cs`

**Interfaces:**
- `ResetSettingInput(string Name, string Level, Guid ScopeId, DateOnly? StartsOn = null)`; validator refuses `Level == "standard"` with field code `setting.reset_standard` and suggestion "Use change_setting to give the standard level a new value."
- `WithdrawSettingChangeInput(Guid SettingId, Guid EntryId)`; `Load` error `SettingRecordNotFound` mapped to `setting.not_found`; `Apply` errors `SettingEntryNotFound`, `SettingEntryStarted`. Both `Permission = "settings.manage"`.

- [ ] **Step 1: Failing tests** with `[Covers]` for happy path, each declared code, `validation.failed` and stale; plus `Reset_ProjectPin_FollowsStandardAgain` (reader returns level `standard` after the reset starts) and `Withdraw_PlannedEntry_OlderValueStaysInForce`.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ResetSettingTests|FullyQualifiedName~WithdrawSettingChangeTests"` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Same filter → PASS.
- [ ] **Step 5: Commit** `feat(settings): reset and withdraw setting changes`.

### Task 7: Seeding the default

**Files:**
- Create: `src/AppTemplate.Api/Features/Settings/SeedSetting.cs`, `src/AppTemplate.Api/Settings/SettingSeeder.cs` (`BackgroundService`), `SettingsSeededHealthCheck.cs`, `SettingStartupReport.cs`
- Modify: `SettingsServiceCollectionExtensions.cs` (register seeder and the health check, no tag `live`, so it counts for `/health` only), `tests/AppTemplate.Api.Tests/Infrastructure/ApiFactory.cs`
- Test: `tests/AppTemplate.Api.Tests/Features/Settings/SeedSettingTests.cs`, `tests/AppTemplate.Api.Tests/Settings/SettingSeederTests.cs`

**Interfaces:**
- `SeedSettingInput(string Name)`; `[Action("seed_setting", "Store a setting's declared default as its first standard value. Does nothing when a value is stored. The app does this itself at startup.", Permission = "settings.manage")]`; `Load` error `SettingNotFound`. No-op when the standard record exists (empty changes).
- `SettingSeeder`: on start and then with backoff (1 s doubling to 1 min), for each catalogue setting without a standard record, `ActionRunner.RunAsync("seed_setting", new { name }, "Default from the setting's declaration", ct)`. Treat `preview.stale` as "someone else seeded". Logs each failure with `[LoggerMessage]`. Stops when all are stored. Option `Settings:SeedOnStartup` (default true).
- `SettingStartupReport`: after seeding, logs a warning for each stored name without a declaration, each clamped standard value, and each setting whose declared default differs from its first stored value.
- `ApiFactory`: set `Settings:SeedOnStartup = false`. Each test host copies a database migrated once per run (`SqliteTestDatabase`, #35), so running `seed_setting` through the pipeline on every host would bring that cost back. Instead, after `_database.Migrate(...)` in `CreateHost`, insert the stored defaults straight into the test database (helper `SeedSettingDefaults()`: one `SettingRecord` with one entry per catalogue setting, `RecordedAt` = `Factory.Time` now, no `History` or outbox rows), the same way `CreateUser` inserts users. Feature tests then see stored defaults, and no test that counts `History`, `list_activity` or change-stream rows (`ListActivityTests`, `ChangeStreamTests`, `HistoryRecordingTests`) sees seed rows. A factory flag `seedSettings: false` leaves them out for the seeder and `seed_setting` tests, which exercise the real path.
- Seeded and later changes raise events, so `list_activity`, the Activity page and the change stream show them like any change. A planned entry whose start arrives raises no event: open pages show the new value on their next refetch, not at that moment (spec §8 accepts this; say so in `AGENTS.md`, Task 13).

- [ ] **Step 1: Failing tests:** `SeedSettingTests`: `[Covers(HappyPath)] Execute_Unseeded_StoresDefaultWithHistory`, `[Covers("setting.not_found")]`, `[Covers(Stale)]`, `Execute_AlreadySeeded_IsNoOp`. `SettingSeederTests` (host with `SeedOnStartup = true` and a database whose migrations run only after a delay): `Seeder_DatabaseNotReady_RetriesThenSeeds` and `Health_BeforeSeeded_Unhealthy_AfterSeeded_Healthy` (Review Focus 5); `Report_ChangedDefault_LogsWarning`.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Seed"` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Same filter → PASS, then the whole fast suite: `scripts/verify.sh api` → `STAGE OK`. Also a test that the direct test seed and `seed_setting` store the same record shape (`SeedSettingTests.Execute_MatchesTestSeed`), so the shortcut cannot drift from production.
- [ ] **Step 5: Commit** `feat(settings): seed declared defaults at startup`.

### Task 8: `list_settings` and `get_setting`

**Files:**
- Create: `src/AppTemplate.Api/Features/Settings/ListSettings.cs`, `GetSetting.cs`, `SettingDtos.cs`, `SettingRecordNames.cs` (`IRecordNames` for `SettingRecord`: the setting's label, plus the scope id for a specific level, so `list_activity` and the Activity page name the record; found by itself)
- Modify: `src/AppTemplate.Api/Auth/RolePermissions.cs` (`settings.read` for `Member` and `Viewer`)
- `list_settings` loads **in full** (AGENTS.md "Lists"): code bounds the number of settings, as with `list_rules`. It returns a plain list, not `Page<T>`, so `PagedQueryRuleTests` does not apply; its `search` is an in-memory filter over label and name.
- Test: `ListSettingsTests.cs`, `GetSettingTests.cs`

**Interfaces:**
- `ListSettingsInput(string? Search = null, string? Level = null, Guid? ScopeId = null)` → `IReadOnlyList<SettingDto>`; `SettingDto(string Name, string Label, string Description, string Type, string Unit, string Owner, string Default, SettingBoundDto? Min, SettingBoundDto? Max, IReadOnlyList<string> Levels, SettingInForceDto InForce, IReadOnlyList<SettingEntryDto> Upcoming, SettingChangeDto? LastChange, IReadOnlyList<SettingRecordRefDto> Records)`; `SettingBoundDto(string Value, string? RuleId, string? RuleStatement, string? Reason)`; `SettingInForceDto(string Value, string Level, Guid? ScopeId, DateTimeOffset? StartsAt, bool IsDefault, bool Clamped)`; `SettingChangeDto(Guid? UserId, string? UserName, DateTimeOffset At, string? Reason)` from the newest `History` row of the record; `SettingRecordRefDto(Guid SettingId, string Level, Guid ScopeId)`. Records whose scope `ISettingLevelScope.IsVisible` refuses are left out. Removed (undeclared) names are not listed.
- `GetSettingInput(string Name, string? Level = null, Guid? ScopeId = null, DateTimeOffset? At = null)` → `GetSettingResult(string Name, SettingInForceDto? InForce, DateTimeOffset? FirstValueAt, IReadOnlyList<SettingEntryDto> Entries)`; `InForce` null when `At` is before the first stored value. Errors `SettingNotFound`, `SettingLevelNotAllowed`, `SettingScopeNotFound`, `validation.failed`.
- Both `Permission = "settings.read"`.

- [ ] **Step 1: Failing tests** with `[Covers]` for each query's happy path and declared codes, plus: `List_ViewerSeesValues`; `List_LastChangeShowsUserAndReason`; `List_ScopeNotVisible_RecordOmitted` (test scope refuses one id); `Get_AtBeforeFirstValue_InForceNullWithFirstValueAt`; `Get_AtThirdMarch_ReturnsValueThenNotNow`; `ListActivity_SettingChange_ShowsRecordName` (in `ListActivityTests`).
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ListSettingsTests|FullyQualifiedName~GetSettingTests"` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Same filter → PASS; `dotnet test --project tests/AppTemplate.Architecture.Tests` → PASS.
- [ ] **Step 5: Commit** `feat(settings): list and read settings`.

### Task 9: Business rules read settings

**Files:**
- Modify: `src/AppTemplate.Domain/Common/Rules/BusinessRule.cs`, `RuleFinding.cs`, `BrokenRule.cs`; `src/AppTemplate.Api/Actions/ActionPipeline.cs` (`InspectRules`); `src/AppTemplate.Api/Features/Rules/ListRules.cs`, `CheckRules.cs`; `src/AppTemplate.Api/Data/RuleOverride.cs` writer in the pipeline
- Modify: `tests/AppTemplate.Architecture.Tests/BusinessRuleTests.cs`
- Test: `tests/AppTemplate.Api.Tests/Domain/RuleStatementTests.cs`, `tests/AppTemplate.Api.Tests/Features/Rules/ListRulesTests.cs`

**Interfaces:**
- `BusinessRule.Settings` (`IReadOnlyList<ISetting>`, default `[]`).
- `BusinessRule.When(DateTimeOffset now, bool broken, string message, string suggestion, DateTimeOffset? retryAfter = null, IReadOnlyList<ISettingValue>? settings = null)`.
- `RuleFinding` gains `IReadOnlyList<ISettingValue> Settings`.
- `static string RuleText.Render(BusinessRule rule, IReadOnlyList<ISettingValue> values)` replaces each `{setting.name}` with the value's `Text` only, and `{setting.name:unit}` with `"{Text} {Unit}"` (the statement usually names the unit itself: "at most {project.open_task_limit} open tasks"); `BrokenRule.From` uses it for `Statement`.
- Pipeline: a finding missing a value for one of `rule.Settings` throws `InvalidOperationException` (→ `internal.unexpected`), naming rule and setting. `RuleOverride` stores the rendered statement.
- `RuleDto` gains `IReadOnlyList<RuleSettingDto> Settings` with `RuleSettingDto(string Name, string Value, string Unit, string Level, DateTimeOffset? StartsAt)`; `list_rules` renders `Statement` with the standard values in force now (via `SettingReader`). `check_rules` renders with the values its `CheckNow` read.
- Architecture test `RuleStatements_PlaceholdersMatchSettings`: every `{…}` in a statement is a declared setting of the rule, and every declared setting appears.

- [ ] **Step 1: Failing tests:** `Render_ReplacesPlaceholderWithValueAndUnit`; `BrokenRule_From_UsesRenderedStatement`; pipeline test with the Note fixture: add a fixture soft rule with a fixture setting, and `Preview_FindingWithoutSettingValue_IsInternalUnexpected`.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~RuleStatementTests|FullyQualifiedName~ListRulesTests"` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** Same filter → PASS; architecture tests → PASS.
- [ ] **Step 5: Commit** `feat(rules): render rule statements from settings`.

### Task 10: The example uses a setting

**Files:**
- Create: `src/AppTemplate.Domain/Projects/ProjectSettings.cs`, `src/AppTemplate.Api/Features/Projects/ProjectSettingLevel.cs`, `OpenTaskLimitImpact.cs`
- Modify: `ProjectRules.cs` (remove `OpenTaskLimit`; `OpenTasksLimit.Statement = "A project has at most {project.open_task_limit} open tasks."`, `Settings = [ProjectSettings.OpenTaskLimit]`, source `Establishes = "The limit itself; the number is the setting project.open_task_limit"`; new `HardRule OpenTasksCap` id `project.open_tasks_cap`, statement "A project never has more than 50 open tasks.", made-up `IndustryCode` source with an example.com link), `Project.cs` (`CheckAddTask(DateTimeOffset now, SettingValue<int> limit)`, `AddTask(TaskItemId id, TaskTitle title, SettingValue<int> limit, DateTimeOffset now)` returning `OneOf<Success, ProjectIsArchived, RuleBlocked>` and enforcing the cap at 50), `AddTask.cs` (reads the setting with the project scope; lists both rules; `RuleBlocked` among `Apply`'s errors), `AddTaskTests.cs`, existing tests that used `ProjectRules.OpenTaskLimit`
- Modify: switch Tasks 5–8 tests from the test-assembly setting to `ProjectSettings.OpenTaskLimit` where that reads better; keep one test setting only if a test needs a type other than `int`.

**Interfaces:**
- `ProjectSettings.OpenTaskLimit` exactly as in spec §2 (`Default = 10`, `Min = SettingBound.Of(1, "A project needs room for one task.")`, `Max = SettingBound.Of(50, ProjectRules.OpenTasksCap)`, `Levels = [ProjectSettings.Level]`, where `public static readonly SettingLevel Level = new("project")` is declared in `ProjectSettings`).
- `ProjectSettingLevel : ISettingLevelScope` with `Level = ProjectSettings.Level`; `IsVisible` is true when the project exists (`Project` is not access-grouped; an app that groups it adds `.VisibleTo(ctx)` here). Registered in the Projects feature with `services.AddSettingLevel<ProjectSettingLevel>()`, so `remove-example` removes it with the folder.
- `OpenTaskLimitImpact : ISettingImpact`: "{n} active projects already have more than {proposed} open tasks." (or null when n = 0; for a project scope, that one project).

- [ ] **Step 1: Failing tests:** `AddTaskTests`: `[Covers("add_task","project.open_tasks_cap")] Preview_FiftyOpenTasks_Blocked`; `Execute_ProjectLimitThree_WarnsOnFourth`; `Execute_StandardLimitChangedToFive_WarnsOnSixth`; `Execute_LimitChangeFlipsWarningSincePreview_ReturnsStaleChangesDiffer`; `Execute_LimitChangeWithoutEffect_Succeeds`; `Preview_FourthTaskWithProjectLimitThree_WarningStatementReadsAtMost3` (statement is exactly "A project has at most 3 open tasks."). `ChangeSettingTests.Preview_LowerLimit_SummaryNamesAffectedProjects`. `ListRulesTests.List_OpenTasksLimit_ShowsValueInForce`.
- [ ] **Step 2:** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Projects|FullyQualifiedName~Settings|FullyQualifiedName~Rules"` → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4:** `dotnet test --solution AppTemplate.slnx` (with `DOCKER_HOST` set as `scripts/verify.sh` does) → PASS; the setting architecture tests from Task 1 now run instead of skipping.
- [ ] **Step 5: Commit** `feat(projects): read the open-task limit from a setting`.

### Task 11: Postgres behaviour

**Files:** Create `tests/AppTemplate.Api.PostgresTests/SettingConcurrencyTests.cs`.

- [ ] **Step 1:** `TwoFirstChanges_SameSetting_OneRecordOneStale` (two parallel executes of `change_setting` for the same project scope; exactly one succeeds, the other is `preview.stale` `concurrent_write`; one row in `SettingRecords`). `Migrations_AddSettings_ApplyOnEmptyDatabase` if the existing migration test does not already cover every migration.
- [ ] **Step 2:** `DOCKER_HOST=unix://$XDG_RUNTIME_DIR/podman/podman.sock dotnet test --project tests/AppTemplate.Api.PostgresTests --filter "FullyQualifiedName~SettingConcurrencyTests"` → PASS (fix if not).
- [ ] **Step 3: Commit** `test(settings): race two first changes on Postgres`.

### Task 12: Web app

Follow `skill:frontend-feature` and AGENTS.md "Frontend rules" and "Client cache"; read the projects and webhooks pages first as the pattern.

**Files:**
- Run `scripts/update-openapi.sh`, then `cd src/web && npm run gen:api`.
- Create: `src/web/src/pages/settings-page.tsx`, `src/web/src/lib/setting-items.tsx` (the menu items), `src/web/e2e/settings.spec.ts`
- Modify: `src/web/src/api/queries.ts` (`settingList = defineList('SettingRecord', 'list_settings')`; no `alsoShows`: the rows hold only setting data, and the last change's user name is read with it), `src/web/src/lib/nav.ts` (`/settings`, label "Settings", permission `settings.read`; **no preload**, like Rules: a value can come into force without any change), `src/web/src/App.tsx` (route in `<RequirePermission permission="settings.read">`), `src/web/src/lib/records.ts` (`SettingRecord: { label: 'Setting', permission: 'settings.read', path: () => '/settings' }`), `src/web/src/lib/change-labels.ts` if the review of `value`, `startsAt` or `withdrawnAt` needs words, `src/web/src/pages/rules-page.tsx` (show each rule's `settings[]` value in force; `ruleList` is never fresh, so it needs no `alsoShows`)
- Modify (example, removed with it): `src/web/src/lib/project-items.tsx` and the project detail page: an "Open-task limit" item that changes or resets this project's own value. This is how a project-level value is made, so the settings page needs no record picker (a roadmap item).

**The page:** `<PageHeader>`, `usePageTitle("Settings")`, `<QueryView>` over `settingList`, `<ListView>` (it loads in full) with columns Label (name below), Value in force (+ unit, level as a `<StatusBadge>`, a "clamped" badge), Range (each end with its rule id linking to `/rules?search=<id>`, or its reason), Next change, Last change (user, relative time, reason). Each row gets an `<ActionMenu>` "Actions for <label>":
  - "Change" (`useCan("settings.manage")`): a `<FormDialog>` for `change_setting` with value, level (from `levels`; a specific level only for an already stored scope of that row), and "Now" or a date. Its review shows `summary` (with the impact sentence) and the warnings `setting.unchanged` and `setting.change_planned`.
  - "Withdraw <date>" per upcoming entry: `<PreviewConfirmDialog>` for `withdraw_setting_change`.
  - "Reset" per stored specific-level record: `<FormDialog>` for `reset_setting`.
  - The history of each stored record with `historyItem`.
  - Items a user may not use are left out (`useCan`), per the frontend rules.

- [ ] **Step 1: Browser test first** in `settings.spec.ts` with `api.onQuery('list_settings', rows)` and `api.onAction(...)`: the list shows value, unit, range and the rule link; a viewer sees no "Change"; change from tomorrow shows the planned warning in the review; withdraw; `expectAccessible(page)` in the light and the dark theme. `cd src/web && npm run test:e2e -- settings` → FAIL.
- [ ] **Step 2: Implement**, then `scripts/verify.sh web` and `scripts/verify.sh e2e` → `STAGE OK`.
- [ ] **Step 3: By hand:** run the AppHost; change the standard limit to 5 from tomorrow, pin one project to 3 now from its page, withdraw the planned change; check that a second browser (`http://bob.localhost:<port>`) updates by itself and the rules page shows the value. Note it for the PR.
- [ ] **Step 4: Commit** `feat(web): add the settings page`.

### Task 13: Docs and skills

**Files:** `docs/superpowers/specs/2026-12-20-runtime-settings-design.md` (replace the access-group bullet in §3 with what Task 2 built: records are not grouped; every setting action and query checks the scope through `ISettingLevelScope.IsVisible`; known limit: `get_history` on a specific-level record needs only `settings.read`), `AGENTS.md` (architecture map: `Common/Settings/`, `Settings/`, `Features/Settings/`, `Api/Settings/`; a "Settings" section with the spec §1 table, levels, start dates, seeding and "never rename", and that a planned value coming into force raises no event, so open pages show it on their next refetch; error and warning codes; `Settings:TimeZone`; `list_settings` under "Lists" as a list loaded in full), `.claude/skills/add-access-groups/SKILL.md` (one line: a grouped scope's `ISettingLevelScope.IsVisible` filters with `.VisibleTo(ctx)`), `.claude/skills/frontend-feature/SKILL.md` only if the settings page added a pattern it lacks, new `.claude/skills/add-setting/SKILL.md`, updates to `.claude/skills/add-business-rule/SKILL.md`, `add-action`, `tdd`, `remove-example` (drop `ProjectSettings`, the project level, the impact and `OpenTasksCap`), `src/AppTemplate.Api/Mcp/McpInstructions.cs` (one sentence: settings are changed with `change_setting`; `list_settings` shows ranges and the rules that set them).

- [ ] **Step 1:** `dotnet test --project tests/AppTemplate.Architecture.Tests --filter "FullyQualifiedName~SkillLintTests"` → PASS.
- [ ] **Step 2:** `scripts/verify.sh` → prints `VERIFY OK`. Paste the last lines in the PR.
- [ ] **Step 3: Commit** `docs: describe runtime settings`.
