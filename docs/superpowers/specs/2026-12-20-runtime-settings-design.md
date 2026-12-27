# Runtime settings: design

Date: 2026-12-20. Status: approved 2026-12-20. Next step: `superpowers:writing-plans`.

Who may change a setting was redesigned later: each setting names its own permissions. See
`docs/superpowers/specs/2026-12-23-housing-example-design.md`.

## Context

Many business apps have numbers that someone outside the code decides and changes: limits, amounts, numbers of days,
times of day. Today the template has two places for numbers, and neither fits:

- `appsettings` and options classes hold technical configuration. They have no owner, no history, no limits, no start
  date, and cannot be changed through an action.
- Business rules keep their numbers as constants, for example `OpenTaskLimit = 10` in
  `src/AppTemplate.Domain/Projects/ProjectRules.cs`. The number is repeated in the rule's statement and source.
  Changing it needs a deploy.

The goal is **runtime settings**: named business values, declared once in code, that people and agents change while
the app runs, through the normal preview → confirm → execute flow, with a reason, history and a start date.

## Decisions by the user

- Approach C: typed declarations in code, dated values in the app's database, changed only through actions; a
  standard level plus one more specific level in the first version (2026-12-19).
- A change never starts before the moment it is saved. No past start dates; a wrong value is fixed from now on, and
  the reason explains it (2026-12-20).
- A start date is a calendar day in the app's own time zone, set once in configuration. "Now" is allowed for urgent
  changes (2026-12-20).
- The default lives in the database: the code's `Default` is written once as the first value, so a later deploy never
  changes what applied in the past (2026-12-20, from the user's question "why can't the default live in the setting?").
- A new change leaves planned changes in place; the preview warns about them (2026-12-20).

Points marked **(my call)** were not discussed. Check those while reading.

## Goals

- Each setting is declared once in the Domain: name, label, description, type, unit, default, allowed range, owner and
  levels.
- Changing a setting is an action: preview, confirm, permission, reason, history.
- A value has a start: now, or a future day. Earlier values are kept, so "what applied on 3 March?" has one stable
  answer. A planned change can be withdrawn before it starts.
- A setting can be stricter than a hard business rule, never looser. The range shows which rule sets each end.
- Two levels: `standard` and a more specific level (the example: one project's own value). The most specific value in
  force wins, and the reader sees which level won.
- A business rule reads its number from a setting. Its statement, `list_rules` and `check_rules` show the value in
  force.
- The preview of a change says what it affects, for example how many records.
- A catalogue (`list_settings`, `get_setting`, web page `/settings`) shows each setting with its value, range, level,
  upcoming changes, who changed it last and why. People and agents get the same information.
- The value an action used can be stored with its result.

## Non-goals

- **Second-person approval.** A separate, generic feature for any action, in its own spec (my call): a preview token
  lasts 300 s and belongs to one user, so approval needs its own stored request. Settings need nothing special for it.
- Past start dates and a second time axis ("what did we believe on 3 March?").
- Caching. Each call reads from the database (see §8).
- A permission per setting. One `settings.manage` permission in v1 (my call).
- Ranges that change on a date (a law that tightens on 1 July). The range is code; a deploy changes it.
- On/off switches, text and lists. Those are feature flags or code. Settings hold only ordered values (§2).
- Levels per user, more than one specific level per setting, import and export.

## Anti-goals

- **A value looser than a hard rule** reaching the domain, by any path: input, stored data or a deploy.
- **A setting change that bypasses an action**, and so bypasses preview, reason or history.
- **Rewriting the past.** Once a value has applied, the answer for that moment never changes because of a later
  entry.
- **A configuration engine.** No expressions, conditions or logic in stored values.
- **Provider-specific SQL** or Postgres-only features (temporal keys need Npgsql EF 11; this repo is on 10.0.4, and
  the fast suite runs on SQLite).

## Approaches considered

**A. Keep constants in code.** Reviewed and tested, nothing to build. Every change needs a deploy, with no owner,
reason or future date. Stays right for numbers set by law: they become the ends of a setting's range (§4).

**B. A key-value store behind `IOptionsMonitor`, or ABP, Orchard Core or Azure App Configuration.** Ready-made, and
ABP has levels (user, tenant, global, default). But changes bypass the template's preview, reason and history; ABP's
docs describe no range, start date or change history; Azure App Configuration refreshes after 30 s by default, and only
when requests arrive. Rejected.

**C. Typed declarations in code, dated values in the app's database, changed through actions.** Chosen by the user.
Preview, permission, reason, history and `[Covers]` come from the existing pipeline. The domain still gets plain
values passed in by actions. The cost is that the template owns it.

**D. A rules engine or decision tables (DMN, Microsoft RulesEngine).** Changes logic, not numbers. arc42 warns that
the rule base "becomes a second programming environment". Rejected.

## The design

### 1. Where each kind of value belongs

| Kind | Who decides | Changes | Lives in |
|---|---|---|---|
| Business setting | A business owner | While running, through an action, with history | This feature |
| Number set by law or contract | An authority | Deploy | Code: a `HardRule`, and the end of a setting's range |
| Technical configuration | The operator | Deploy or restart | `appsettings`, options classes |
| Secret | The operator | Rotation | Environment or secret store; never a setting |
| Feature flag | The team | Temporary, chooses a code path | A flag library; not in this feature |

`AGENTS.md` gets this table.

### 2. Declaring a setting (Domain)

New folder `src/AppTemplate.Domain/Common/Settings/`. A setting is a `static readonly` field in
`<Aggregate>Settings.cs`, next to `<Aggregate>Rules.cs`:

```csharp
public static class ProjectSettings
{
    public static readonly Setting<int> OpenTaskLimit = new()
    {
        Name = "project.open_task_limit",          // permanent, like rule ids and event names
        Label = "Open tasks per project",
        Description = "Above this many open tasks, adding a task warns.",
        Unit = "tasks",
        Owner = "Project office",
        Default = 10,
        Min = SettingBound.Of(1, "A project needs room for one task."),
        Max = SettingBound.Of(50, ProjectRules.OpenTasksCap),   // set by a hard rule
        Levels = [SettingLevels.Project],                       // standard is always allowed
    };
}
```

- `Setting<T>` requires `T : struct, IComparable<T>, IParsable<T>, IFormattable`. v1 documents four: `int`,
  `decimal`, `TimeSpan`, `TimeOnly` (my call). An app can use its own type that meets the constraint.
- A non-generic `ISetting` base exposes the name, texts, type name, unit, levels and the range as text, for the
  catalogue.
- `Name` matches `^[a-z_]+\.[a-z_]+$`, is unique, and is never renamed. `Label` and the texts may change freely.
- Stored values are canonical invariant text (`IFormattable` with `CultureInfo.InvariantCulture`; ISO-like for
  `TimeSpan` and `TimeOnly`, decided by the builder). Changing a setting's type means a new name.
- `SettingBound<T>` holds a value and either a `BusinessRule` that sets it or a short reason. The default must lie
  inside the range: an architecture test checks it.
- **`Default` is only the starting value** (decided 2026-12-20, see §3a). It is written once into the database as the
  setting's first standard value. After that the stored value is the truth, and editing `Default` in code changes
  nothing in a database that already has the setting.
- A level is a name declared in the Domain (`SettingLevels.Project = new("project")`). `standard` is built in.
- `SettingValue<T>` is what the domain receives: `Value`, `Level`, `ScopeId` (null for standard), `EntryId` (null for
  the default), `StartsAt`, `IsDefault`, `Clamped`. An aggregate that must keep the value it started with stores
  these fields itself (app concern; the skill shows how).

### 3. Storing values: one aggregate per setting and scope

`SettingRecord : AggregateRoot<SettingRecordId>` in `src/AppTemplate.Domain/Settings/` (framework; `remove-example`
keeps it), with `[ReadPermission("settings.read")]`.

| Table | Columns | Notes |
|---|---|---|
| `SettingRecords` | `Id`, `Name`, `Level`, `ScopeId`, `Version` | Unique `(Name, Level, ScopeId)`. `ScopeId` is `Guid.Empty` for standard, never null, so the unique index works the same on both providers (my call) |
| `SettingEntries` | `Id`, `RecordId`, `Value` (text, null = reset), `StartsAt` (null = when saved), `RecordedAt`, `WithdrawnAt` | Child entities of the record |

- **Why per setting and scope:** the `Version` check and history are then per value. Two people changing different
  settings never make each other's previews stale. One project's own limit has its own history.
- The id is a GUID from `ctx.NewId()`, so creates follow the existing rules. A record exists only once a value was
  set; until then the default applies. Two racing first changes hit the unique index, which PR 17 turns into
  `preview.stale` (`concurrent_write`).
- **Start "now":** `StartsAt` stays null and `RecordedAt` is stamped by the pipeline at commit, after the change-set
  hash, the same way it bumps `Version`. The effective start is `StartsAt ?? RecordedAt`. This keeps preview and
  execute equal although they run at different moments. It needs one small framework seam: an interface the pipeline
  recognises on added entities, with the stamped property excluded from `ChangeSetReader` like `Version` (builder
  picks the names).
- **Start on a day:** input `startsOn` (a date) becomes midnight of that day in `Settings:TimeZone`, an IANA zone in
  `appsettings` (default `UTC`, my call), stored as a `DateTimeOffset`. It must be after today in that zone, checked
  against the clock at execute.
- **Withdraw:** a planned entry that has not started gets `WithdrawnAt`. A started entry cannot be withdrawn; you
  schedule a new value instead.
- **Reset:** an entry with `Value = null` means "follow the standard value" from its start. Only a specific level can
  be reset; the standard level always holds a value.
- **Events** (none is an `IWebhookEvent`): `setting.value_scheduled`, `setting.value_reset`,
  `setting.change_withdrawn`, each with name, level, scope id, entry id, value (when any) and `startsOn` (null for
  now).
- **Access groups (as built):** setting records are not access-grouped. Every setting action and query checks the
  scope through its level's `ISettingLevelScope.IsVisible`, which answers false for a missing scope and for one the
  caller may not see (a grouped scope filters with `.VisibleTo(ctx)`), so the error, `setting.scope_not_found`,
  reveals nothing. Known limit: history does not check the scope. A user with `settings.read` and `history.read`
  sees each specific-level record's changes, values and scope id in `list_activity` without knowing its id, reads
  them with `get_history`, and gets its change hints, because those readers hide records only by access groups.
  Nothing in the example is grouped yet, so nothing is exposed; a level with hidden scopes needs this decided first.
- Only start moments are stored, never periods, so overlaps cannot exist. Entries are loaded per record and resolved in
  memory: SQLite cannot compare `DateTimeOffset` in SQL, and a record has few entries.

### 3a. The default is stored, not read from code

A default read from code at every call would rewrite the past: a deploy that changes `Default` from 10 to 12 would
make "what applied on 3 March?" answer 12 for a setting nobody had changed. So the default is stored like any value:

- At startup, a hosted service lists declared settings that have no standard record and calls the internal action
  `seed_setting` for each through `ActionRunner` (system caller, reason "Default from the setting's declaration").
  The entry starts when it is saved. History shows it like any change.
- `seed_setting` is a normal mutation with `[Covers]`, but hidden from MCP and the web app (builder: reuse or add a
  registry flag for in-process-only actions; if none exists, it needs `settings.manage` like the others). It does
  nothing when the record exists, so several instances starting at once are safe; the loser of a race gets
  `preview.stale` and the record is there.
- A setting added by a later deploy is seeded at that deploy's first start. Asked about a moment before its first
  stored value, `get_setting` returns `inForce: null` and `firstValueAt` (my call): the app had no such setting then.
- If a call reads a setting before its seed has committed, `SettingReader` returns the declared default with
  `IsDefault = true`. The same holds for an `at` before the first stored value, so the domain always gets a value;
  `get_setting` still shows `inForce: null` there (my call).
- **When seeding cannot run** (the database is down, or production has not migrated yet, since `Program.cs` migrates
  only in Development): the seeder retries with backoff until it succeeds, logs each failure, and a readiness health
  check stays unhealthy until every declared setting is stored (my call). So a failed seed is never silent, and calls
  in the meantime get the flagged default. In tests, the seed runs after `ApiFactory` migrates (builder decides how).
- Changing `Default` in code later affects only databases where the setting was never seeded: new installs and tests.
  Startup logs a warning when the declared default differs from the first stored standard value, so the difference
  is visible, not silent.
- Tests: `ApiFactory` seeds on startup like production, so feature tests see the defaults. Tests that count history
  rows must ignore the seed rows or start after them (builder decides how; the history and outbox assertions in
  existing tests must keep passing).

### 4. Resolving the value in force

`SettingReader` in the Api, reached as `ctx.Settings` on `ActionContext`:

```csharp
SettingValue<int> limit = await ctx.Settings.Get(ProjectSettings.OpenTaskLimit, SettingScope.Of(SettingLevels.Project, projectId));
```

1. Scopes are tried from most to least specific: the scopes passed, then standard.
2. For one scope: among entries not withdrawn whose effective start is ≤ the moment asked about (default now), take the
   latest start; on a tie, the latest `RecordedAt`.
3. A value wins; a reset entry or no entry falls through to the next scope. Standard always has a value once seeded
   (§3a).
4. A value outside the declared range counts as the nearest end, with `Clamped = true` (my call). For a rule-set end
   that is the strictest value the rule allows; it is also the closest to what the owner chose.
5. A stored value that does not parse fails the call as `internal.unexpected` (a type change without a new name is a
   programming error).

- Reads are untracked: a tracked record would join the preview's aggregate versions (the same reason roles are
  untracked in the auth design).
- Each value read in a call is recorded in `ActionContext.SettingsUsed` (name, level, scope id, entry id, value). The
  history-cause thread can store it (§11).
- `Get` takes an optional `at` for queries and the scheduler.

### 5. Changing values: actions

All three need `settings.manage`, which in the shipped roles only `admin` has (my call). Validators live in
`SettingValidators.cs`.

| Action | Input | Own errors |
|---|---|---|
| `change_setting` | `name`, `value` (string), `level` (default `standard`), `scopeId`, `startsOn` (date, null = now) | `setting.not_found`, `setting.level_not_allowed`, `setting.scope_not_found`, `setting.out_of_range`, `setting.starts_in_past`, `validation.failed` |
| `reset_setting` | `name`, `level` (not `standard`), `scopeId`, `startsOn` | same minus `setting.out_of_range` |
| `withdraw_setting_change` | `settingId`, `entryId` | `setting.entry_not_found`, `setting.entry_started` |

- `value` arrives as a string and is parsed by the setting's type. A parse failure is `validation.failed` with field
  code `setting.value_invalid` and the expected format in the suggestion.
- `setting.out_of_range` (422) carries `details` `min`, `max` and, per end, the rule id and statement that set it. The
  suggestion names the allowed range.
- A level is usable when the setting declares it, and its scope must exist. Each level is registered once in the Api
  with an existence check (the `project` level checks `Projects`) (my call).
- A change is a no-op with the warning `setting.unchanged` only when the **same record** already holds that value at
  that start. Setting a project to 10 while it follows a standard 10 is a real change: it pins the project, which then
  keeps 10 when the standard moves (my call). `reset_setting` undoes a pin.
- **Planned changes stay.** A new change never withdraws or moves entries already planned on the same record (user,
  2026-12-20). When one starts later than the new change, the preview warns with `setting.change_planned`, naming
  each planned value and start: "8 is planned from 1 July and will replace this value." The token binds warnings, so
  a plan added between preview and execute makes it stale.
- **Impact in the preview:** a setting may have one Api-side `ISettingImpact<T>` that loads a count and returns one
  sentence, such as "3 active projects already have more than 8 open tasks." It is added to the preview's `summary`,
  which the token does not bind, so a count that moves by one does not make the preview stale (my call). The example
  ships one for `project.open_task_limit`.

### 6. Business rules read settings

- `BusinessRule` gains `Settings` (the `ISetting`s it uses). Its `Statement` names each one in braces:
  `"A project has at most {project.open_task_limit} open tasks."`
- `When(...)` gains the `SettingValue`s used. `RuleFinding` keeps them, and `BrokenRule.From` renders the statement
  with the values and units. A finding that lacks a declared setting fails as `internal.unexpected`; an architecture
  test checks that every placeholder is declared and every declared setting appears.
- The source keeps the authority, not the number: `Establishes = "The limit itself; the number is the setting
  project.open_task_limit"`. The number's own source is the setting's history (who, when, why).
- `list_rules` renders each statement with the standard value in force now and adds `settings[]`: name, value, unit,
  level, `startsAt`. `check_rules` renders with the values it read for that aggregate.
- `RuleOverride.Statement` stores the rendered text, so an override stays explainable after the value changes.
- Numbers set by law stay in code, as the end of a range (`SettingBound.Of(50, ProjectRules.OpenTasksCap)`) and in the
  hard rule that enforces them.

**The example becomes:** `AddTask` reads `ProjectSettings.OpenTaskLimit` with the project scope and passes it to
`Project.AddTask` and `Project.CheckAddTask`. A new example hard rule `project.open_tasks_cap` ("A project never has
more than 50 open tasks.", made-up industry code) blocks at 50 and sets the setting's maximum. `OpenTaskLimit` the
constant goes away. This shows "stricter, never looser" end to end.

### 7. A setting changes between preview and execute

No new token field (my call). The token already binds the change set and the rule warnings, and a broken rule's
message and statement now include the number. So:

- If the new value changes the outcome (a warning appears or disappears, or its text changes), execute fails with
  `preview.stale`, reason `changes_differ`, as today.
- If the outcome is the same, execute goes ahead with the current values. The user confirmed the outcome, and it did
  not change.
- The setting actions themselves are guarded by their record's `Version` like any aggregate.
- An action does not lock the settings it read. A setting change that commits between the read and the save counts as
  coming after the action; the action's recorded `SettingsUsed` shows what it used.

### 8. Caching and several instances

No cache in v1. One indexed query per call for the records it reads, as the auth design does for roles. A change
applies on the next call on every instance; a planned change applies at its start without any refresh. `HybridCache`
can come later behind `SettingReader` without changing callers.

### 9. Deploys that change declarations

| Change | Effect |
|---|---|
| Rename | Not allowed: names are permanent. Change `Label` instead |
| Remove | Stored rows stay and remain readable in `get_history`; the catalogue omits them; startup logs a warning naming them |
| Narrow the range | A stored value outside counts as the nearest end (`Clamped`); the catalogue flags it; startup logs a warning |
| Change the default | No effect where the setting is already stored; used only for new installs and tests. Startup logs a warning when it differs from the first stored value. To change the value in force, use `change_setting` |
| Add a setting | Seeded at the deploy's first start (§3a) |
| Change the type | Needs a new name; an unreadable stored value fails as `internal.unexpected` |

### 10. Catalogue

| Query | Input | Output |
|---|---|---|
| `list_settings` | optional `search`, `level`, `scopeId` | Per setting: name, label, description, type, unit, owner, default, `min`/`max` (value plus rule id and statement, or reason), levels, value in force (value, level, scope, `startsAt`, `clamped`), upcoming entries, last change (user name, time, reason, from `History`), `settingId` per stored record |
| `get_setting` | `name`, optional `level`, `scopeId`, `at` | The value in force at `at`, which level won, and the record's entries in order |

Both need `settings.read`. `member` and `viewer` get it (my call). Errors: `setting.not_found`, `validation.failed`.

**Web app.** A `/settings` page (my call): a `<DataTable>` of settings with value, unit, range (the rule shown beside a
rule-set end), level, next change and last change; a change dialog (value, level and scope, "now" or a date) through
`<PreviewConfirmDialog>`, showing the impact sentence; withdraw for planned entries; a `<HistoryButton>` per stored
record. The `/rules` page shows each rule's value in force.

### 11. What the other threads need to know

- **History cause:** `ActionContext.SettingsUsed` lists each setting value a call read. The cause design decides
  whether and where an execute stores it. Settings need no field of their own in `History`.
- **Durable scheduler:** read delays and limits through `SettingReader` when a job runs, with `at` when it matters.
  The scheduler decides whether a changed delay moves jobs already planned; settings raise
  `setting.value_scheduled` and friends, which a handler can react to.
- **Approval:** a later, generic spec. It wraps any action, so settings need no change for it.

## Constraints

- `AGENTS.md` golden rules hold: OneOf only, no hand-written endpoints, validation never throws, every state change
  through an action, every action has `[Covers]` for happy path, each error and stale.
- The Domain references only OneOf; `Setting<T>`, `SettingValue<T>` and the aggregate are plain .NET.
- Builds on `main`, where the auth foundation, access groups and live updates are merged. Setting changes stream like
  any other committed change; a planned value coming into force raises no event.
- One migration for both providers via `scripts/add-migration.sh`.

## Tests

- **Domain/resolution:** latest start wins; tie by `RecordedAt`; reset falls through; withdrawn entries ignored;
  clamped values; declared default before the seed commits; the project level beats standard.
- **Seeding:** first start seeds every declared setting once, with a history row; a second start seeds nothing; a
  changed `Default` does not change a stored value and logs a warning; two hosts starting at once leave one record.
- **Feature tests:** `ChangeSettingTests`, `ResetSettingTests`, `WithdrawSettingChangeTests`, `ListSettingsTests`,
  `GetSettingTests` with `[Covers]` for each error and stale; "now" preview then execute after the clock moves still
  matches; `startsOn` today is refused, tomorrow accepted, in `Settings:TimeZone`.
- **Example:** `AddTaskTests` with a project-level limit, the standard limit, and the cap blocking at 50; a setting
  change that flips the warning makes an open `add_task` preview stale; one that does not, does not.
- **Rules:** `list_rules` and `check_rules` show the value in force; rendered statement in the warning and in
  `RuleOverrides`.
- **Architecture:** setting names unique and well formed; defaults inside ranges; rule placeholders match declared
  settings; `SettingRecord` has `[ReadPermission]`; collections asserted non-empty first.
- **Postgres:** the unique `(Name, Level, ScopeId)` under two racing first changes; both migration sets.
- **By hand:** change the limit for one project and for the standard level in the running app; say so in the PR.

`scripts/verify.sh` prints `VERIFY OK`.

## Docs and skills

- `AGENTS.md`: a "Settings" section with the table from §1, the architecture map, the new error codes.
- New `skill:add-setting`; updates to `skill:add-business-rule` (a rule that reads a setting), `skill:add-action`
  (reading `ctx.Settings`), `skill:remove-example` (drop `ProjectSettings` and the project level), `skill:tdd`.

## Risks

- **A developer edits `Default` and expects it to apply.** It applies only to new installs (§3a). The startup warning
  and `skill:add-setting` say so.
- **Seed rows in history** may surprise existing tests that count rows; the builder handles them as in §3a.
- **Clamping hides a misconfiguration** until someone reads the catalogue or the log. The flag and the warning are the
  mitigation.
- **One extra query per action that reads settings.** Small and indexed; caching is the later fix.

## Left to the builder

- Type, file and table names within the conventions above.
- The canonical text format of `TimeSpan` and `TimeOnly`, and how the commit-time stamp seam is named.
- How the impact sentence reaches `Summarize`, which is synchronous and runs after `Load`.
- Task order and commit boundaries.
