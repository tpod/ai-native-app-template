# Topics and Setting Permissions Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Business rules and settings can be filtered by topic and more, and each setting says who may change it.

**Architecture:** A `Topic` is a required property of every rule and setting, declared in the Domain. A setting also names two permissions: one for its standard value, one for a scope's own value. The three setting actions need the entry permission `settings.change`, then ask `SettingLookup` for the setting's own permission and `ISettingLevelScope.MayChange` for the scope. The two catalogue queries filter on the server; the web pages use the same fields to filter in the browser.

**Tech Stack:** .NET 10, OneOf, FluentValidation, xUnit v3 + Shouldly, React + TanStack Query, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-23-housing-example-design.md`, sections "Topics and filters" and "Who may change a setting". This is part 1 of its build order. Housing itself is not part of this plan.

## Global Constraints

- The golden rules in `AGENTS.md` hold. `AppTemplate.Domain` references only OneOf.
- A topic never decides access. No free tags.
- Every rule and setting has exactly one topic. Topic ids match `^[a-z_]+$`; ids and labels are unique.
- Both permissions of a setting default to `settings.manage`. `seed_setting` keeps `settings.manage`. The entry permission is `settings.change`.
- Refusals: `auth.forbidden` with the missing permission, `auth.record_forbidden` for a scope the caller may see but not change. A hidden scope still answers `setting.scope_not_found`.
- Reading is not limited per setting: everyone with `settings.read` sees every value.
- The system (`ctx.User` is null) may change every setting.
- Framework tests use the Notes fixture and `TestSettings`, never Projects.
- No migration: nothing in this plan changes the database.
- While working, run only the focused tests of the task. `scripts/verify.sh` runs once, in Task 6.
- Commit after each task, with a Conventional Commit and the session's attribution trailer.

**My calls, for the project owner to check**

1. `Member` gets `settings.change`. It opens nothing by itself. The example setting `project.open_task_limit` then lets anyone with `projects.write` set a project's own limit; the standard value stays with administrators. This gives the feature a visible use until housing arrives.
2. An unknown topic is an error that lists the topics, not an empty list, so an agent notices a typing mistake.

## Review Focus

1. **Someone with `settings.change` withdraws an administrator's planned standard value.** Refused with `auth.forbidden`. Task 3.
2. **The right to change a scope disappears between preview and execute.** Execute fails and the old value stays. Task 3.
3. **A setting was removed from the code, but a planned change is still stored.** Withdrawing it needs `settings.manage`. Task 3.
4. **In-process code changes a setting.** `ActionRunner` succeeds without a user. Task 3.
5. **A topic that only rules use is given to `list_settings`.** An empty list, not an error. Task 4.

---

### Task 1: Topics on rules and settings

**Files:**
- Create: `src/AppTemplate.Domain/Common/Topic.cs`, `src/AppTemplate.Domain/Users/UserTopics.cs`, `src/AppTemplate.Domain/Projects/ProjectTopics.cs`
- Modify: `src/AppTemplate.Domain/Common/Rules/BusinessRule.cs`, `src/AppTemplate.Domain/Common/Settings/ISetting.cs`, `src/AppTemplate.Domain/Common/Settings/Setting.cs`
- Modify (declarations): `src/AppTemplate.Domain/Users/UserRules.cs`, `src/AppTemplate.Domain/Projects/ProjectRules.cs`, `src/AppTemplate.Domain/Projects/ProjectSettings.cs`
- Modify (test declarations): `Settings/TestSettings.cs`, `Settings/SettingsStartupTests.cs`, `Domain/BusinessRuleTests.cs`, `Domain/SettingTests.cs`, `Domain/SettingResolverTests.cs`, `Domain/RuleStatementTests.cs`, `Fixtures/Notes/NoteRules.cs`, `Fixtures/Notes/SettingRuleNoteFixture.cs` in `tests/AppTemplate.Api.Tests`; `BusinessRuleTests.cs`, `SettingTests.cs` in `tests/AppTemplate.Architecture.Tests`
- Test: `tests/AppTemplate.Architecture.Tests/TopicTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record Topic(string Id, string Label)` in `AppTemplate.Domain.Common`. Its remarks say that it never decides access.
  - `public required Topic Topic { get; init; }` on `BusinessRule` and `Setting<T>`; `Topic Topic { get; }` on `ISetting`.
  - `UserTopics.Users` = `new("users", "Users")`; `ProjectTopics.Projects` = `new("projects", "Projects")`.
  - Test topics: `TestSettings.Topic` = `new("test", "Test")`; `NoteRules.Topic` = `new("notes", "Notes")`.

Each topic lives in its own `<Aggregate>Topics` class, because a rule class and a settings class both read it, and two classes that read each other's static fields start with nulls.

- [ ] **Step 1: Write the failing tests** in `TopicTests`, over every static field of type `Topic` in the Domain assembly (`Declared()`), every rule from `BusinessRuleTests.DeclaredRules` and every setting from `SettingDeclarations.In`:

```csharp
[Fact]
public void Topics_AreUniqueAndWellFormed()
{
    var topics = Declared();
    topics.ShouldNotBeEmpty();
    topics.Where(t => !IdPattern().IsMatch(t.Id) || string.IsNullOrWhiteSpace(t.Label)).ShouldBeEmpty();
    topics.Select(t => t.Id).ShouldBeUnique();
    topics.Select(t => t.Label).ShouldBeUnique();
}

[Fact]
public void RulesAndSettings_UseADeclaredTopic()
{
    var used = Used(); // (string Name, Topic? Topic) of each rule and setting
    used.ShouldNotBeEmpty();
    used.Where(u => u.Topic is null || !Declared().Any(t => ReferenceEquals(t, u.Topic))).Select(u => u.Name)
        .ShouldBeEmpty("Use a topic declared in <Aggregate>Topics.cs. A null one means its class started later.");
}
```

`UserTopics` always exists, so neither test needs a `GuardConditions` skip after the example is removed.

- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Architecture.Tests --filter "FullyQualifiedName~TopicTests"`. Expected: the build fails, `Topic` does not exist.
- [ ] **Step 3: Implement** the interfaces above and give every declaration listed under Files its topic. User rules use `UserTopics.Users`; Projects rules, the cap and the setting use `ProjectTopics.Projects`. The compiler names any declaration that is missed.
- [ ] **Step 4: Run** the filter of Step 2, then `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Domain"`. Expected: PASS.
- [ ] **Step 5: Commit** `feat(rules): give every business rule and setting a topic`.

---

### Task 2: Filters on `list_rules`

**Files:**
- Create: `src/AppTemplate.Api/Features/Rules/TopicCatalog.cs`, `src/AppTemplate.Api/Features/Rules/RuleValidators.cs`
- Modify: `src/AppTemplate.Api/Features/Rules/ListRules.cs`, and the place that registers `SettingLookup` (`src/AppTemplate.Api/Settings/SettingsServiceCollectionExtensions.cs`) for the singleton
- Test: `tests/AppTemplate.Api.Tests/Features/Rules/ListRulesTests.cs`

**Interfaces:**
- Consumes: `Topic` (Task 1).
- Produces:
  - `public sealed class TopicCatalog(ActionRegistry registry, SettingCatalog settings)` with `IReadOnlyList<Topic> All` (distinct topics of all guarding rules and all settings, by id).
  - `public sealed record TopicDto(string Id, string Label)` with `static TopicDto From(Topic topic)`.
  - `internal static class TopicRules` with `static void AddTopicRule<T>(AbstractValidator<T> validator, Expression<Func<T, string?>> topic, TopicCatalog topics)`: null passes; an unknown id fails with field code `topic.unknown`, message `There is no topic '<id>'.` and suggestion `Use one of these topics: notes, projects, users.` (the real ids).
  - `ListRulesInput(string? Search = null, string? Action = null, string? Topic = null, RuleStrength? Strength = null, SourceType? SourceType = null, bool? ConcernsMe = null)`.
  - `RuleDto` gains `TopicDto Topic` after `Owner` and `bool ConcernsMe` at the end.

- [ ] **Step 1: Write the failing tests** in `ListRulesTests`. `Ids(q)` returns the ids in the answer.
  - `Query_FixtureRules_ListsRuleWithSourcesAndActions`: also assert `topic.id` is `notes` and `topic.label` is `Notes`.
  - `Query_Topic_KeepsOnlyThatTopic`: `{ topic = "users" }` gives exactly `user.admin_by_admin`, `user.no_self_grant`, `user.own_admin_role`, `user.two_admins`.
  - `Query_UnknownTopic_ListsTheTopics`, with `[Covers("list_rules", "validation.failed")]`: `{ topic = "user" }` gives 422, field `topic`, code `topic.unknown`, and a suggestion containing `users`.
  - `Query_Strength_KeepsOnlySoft`: `{ topic = "users", strength = "soft" }` gives exactly `user.own_admin_role`, `user.two_admins`.
  - `Query_SourceType_LooksAtBindingSourcesOnly`: for `sourceType` = each `SourceType`, every returned rule has a source with that type and weight `binding`. Name one fixture rule in `NoteRules.cs` whose background source has a type its binding sources lack, and assert it is absent for that type; add such a background source to `NoteRules.LongNotesWait` if none has one.
  - `Query_ConcernsMe_FollowsTheCallersPermissions`: as a `Viewer`, `{ topic = "users", concernsMe = true }` is empty and `concernsMe = false` gives the four user rules, each with `concernsMe` false. As the administrator, `concernsMe = true` gives all four.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ListRulesTests"`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement.** A rule concerns the caller when `ctx.User` is null or `ctx.User.Can(permission)` holds for at least one action it guards. `concernsMe: false` keeps the others; null keeps all. All filters combine with AND. Extend the description: `topic, strength, sourceType (binding sources only) and concernsMe (rules that guard an action you may use) narrow the list.`
- [ ] **Step 4: Run** the filter again, and `--filter "FullyQualifiedName~CoverageTests"` in the architecture project. Expected: PASS.
- [ ] **Step 5: Commit** `feat(rules): filter list_rules by topic, strength, source and what concerns the caller`.

---

### Task 3: Who may change a setting

**Files:**
- Create: `src/AppTemplate.Domain/Common/Settings/SettingPermissions.cs`
- Modify: `ISetting.cs` and `Setting.cs` in `src/AppTemplate.Domain/Common/Settings/`
- Modify: `src/AppTemplate.Api/Settings/ISettingLevelScope.cs`; `SettingLookup.cs`, `ChangeSetting.cs`, `ResetSetting.cs`, `WithdrawSettingChange.cs` in `src/AppTemplate.Api/Features/Settings/`
- Modify: `KnownPermissions.cs`, `RolePermissions.cs`, `AuthEndpoints.cs` in `src/AppTemplate.Api/Auth/`
- Modify: `src/AppTemplate.Domain/Projects/ProjectSettings.cs`, `src/AppTemplate.Api/Features/Projects/ProjectSettingLevel.cs`
- Test: `ChangeSettingTests.cs`, `ResetSettingTests.cs`, `WithdrawSettingChangeTests.cs` in `tests/AppTemplate.Api.Tests/Features/Settings/`; `tests/AppTemplate.Api.Tests/Settings/TestSettings.cs`; `PermissionTests.cs`, `SettingTests.cs` in `tests/AppTemplate.Architecture.Tests/`

**Interfaces:**
- Produces:
  - `public static class SettingPermissions { public const string Manage = "settings.manage"; public const string Change = "settings.change"; }`
  - On `ISetting`: `string ChangePermission { get; }` (standard value) and `string ScopeChangePermission { get; }` (own values). On `Setting<T>` both are `init` with default `SettingPermissions.Manage`.
  - On `ISettingLevelScope`: `Task<bool> MayChange(Guid scopeId, ActionContext ctx)`, without a default implementation, so every level must answer. It is asked only for a visible scope and only after the permission check, and never when `ctx.User` is null.
  - On `SettingLookup`: `Task<OneOf<Success, AuthForbidden, AuthRecordForbidden>> CheckChange(ISetting? setting, SettingScope? scope, ActionContext ctx)`. A null setting, which is no longer declared, needs `SettingPermissions.Manage`. `AuthRecordForbidden` carries the level name and the scope id.
  - `KnownPermissions.From(ActionRegistry registry, IEnumerable<Type> aggregateRoots, IEnumerable<ISetting> settings)`.

- [ ] **Step 1: Prepare the fixture.** `TestSettings.Limit` gets `ScopeChangePermission = "rules.read"`, which a member holds and which belongs to the framework. `TestSettings.Window` keeps the defaults. `TestTeamLevel` gets `HashSet<Guid> Changeable { get; } = []`, and `MayChange` answers from it. In the three test classes, `Member()` creates a user with `Role.Member` and signs in.

- [ ] **Step 2: Write the failing tests.** In each case the team is in `Teams.Visible`.

| Test | Class | Call as | Expected |
|---|---|---|---|
| `Change_OwnTeam_MemberMay` | Change | member, team in `Changeable` | succeeds; `ReadLimit(TeamId)` is the new value |
| `Change_StandardValue_MemberIsRefused`, `[Covers("change_setting", "auth.forbidden")]` | Change | member, standard | 403 `auth.forbidden`, `details.permission` = `settings.manage` |
| `Change_OtherTeam_MemberIsRefused`, `[Covers("change_setting", "auth.record_forbidden")]` | Change | member, team not in `Changeable` | 403 `auth.record_forbidden`, `details.aggregateType` = `team` |
| `Change_HiddenTeam_MemberSeesNotFound` | Change | member, team not in `Visible` | 404 `setting.scope_not_found` |
| `Change_Viewer_NeedsSettingsChange` | Change | viewer | 403 `auth.forbidden`, `details.permission` = `settings.change` |
| `Execute_TeamLostSincePreview_KeepsOldValue` | Change | member; remove the team from `Changeable` after the preview | 409 `preview.stale`, `details.cause.code` = `auth.record_forbidden`; the value is unchanged |
| `Change_InProcess_NeedsNoUser` | Change | `ActionRunner` with `Cause.Job("test-job", "1")`, standard | succeeds |
| `Reset_OwnTeam_MemberMay` | Reset | member, team in `Changeable` | succeeds |
| `Reset_OtherTeam_MemberIsRefused`, `[Covers("reset_setting", "auth.record_forbidden")]` | Reset | member | as Change |
| `Reset_SettingWithoutPermission_MemberIsRefused`, `[Covers("reset_setting", "auth.forbidden")]` | Reset | member, the team value of `test.window`, see below | 403, `settings.manage` |
| `Withdraw_OwnTeam_MemberMay` | Withdraw | member, planned team value | succeeds |
| `Withdraw_StandardValue_MemberIsRefused`, `[Covers("withdraw_setting_change", "auth.forbidden")]` | Withdraw | member, planned standard value | 403, `settings.manage` |
| `Withdraw_OtherTeam_MemberIsRefused`, `[Covers("withdraw_setting_change", "auth.record_forbidden")]` | Withdraw | member | as Change |
| `Withdraw_UndeclaredSetting_NeedsManage` | Withdraw | member, then administrator, on a record inserted as `test.gone` with a planned standard value | 403 `settings.manage`, then succeeds |

  The second fixture setting for `Reset_SettingWithoutPermission_MemberIsRefused` is `test.window` with `Levels = [Team]` added; its own values then need `settings.manage`.

  In `PermissionTests`:
  - `SettingPermissions_AreWellFormed`: `ChangePermission` and `ScopeChangePermission` of every declared setting match `PermissionPattern`.
  - `Known_IncludesPermissionsOnlySettingsName`: `KnownPermissions.From` with a setting whose `ScopeChangePermission` is `sample.settings` contains `sample.settings`. Without this, a role could not be granted `buildings.settings` later.

- [ ] **Step 3: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~Features.Settings"`. Expected: the build fails, then the new tests FAIL.
- [ ] **Step 4: Implement.**
  - The three actions get `Permission = SettingPermissions.Change`, declare `AuthForbidden` and `AuthRecordForbidden` in `Load`, and call `CheckChange` right after the setting and scope are resolved: in `change_setting` before the impact sentence, and in every action before `FindOrCreate`.
  - `withdraw_setting_change` looks the setting up by `record.Name` after its own not-found checks, and builds the scope from `record.Level` and `record.ScopeId`.
  - `Role.Member` gets `settings.change`. `ProjectSettings.OpenTaskLimit` gets `ScopeChangePermission = "projects.write"`; `ProjectSettingLevel.MayChange` answers true, because every project is open to everyone with that permission.
  - `AuthEndpoints` passes `SettingCatalog.All`; `PermissionTests` passes `SettingDeclarations.In(typeof(Entity<>).Assembly)`.
  - Each description ends with: `Some values need a permission of their own; list_settings shows in canChange which ones you may change.`
- [ ] **Step 5: Run** the filter of Step 3, `--filter "FullyQualifiedName~Auth"`, `--filter "FullyQualifiedName~Mcp"`, and the whole architecture project. Expected: PASS. Where a test listed a member's tools or permissions, add the three setting tools and `settings.change`, and nothing else.
- [ ] **Step 6: Commit** `feat(settings): let each setting say who may change it`.

---

### Task 4: Filters on `list_settings`

**Files:**
- Modify: `ListSettings.cs`, `SettingDtos.cs`, `SettingValidators.cs`, `SettingLookup.cs` in `src/AppTemplate.Api/Features/Settings/`
- Test: `tests/AppTemplate.Api.Tests/Features/Settings/ListSettingsTests.cs`

**Interfaces:**
- Consumes: `TopicDto`, `TopicCatalog`, `TopicRules.AddTopicRule` (Task 2); `CheckChange` (Task 3).
- Produces:
  - `ListSettingsInput(string? Search = null, string? Level = null, Guid? ScopeId = null, string? Topic = null, bool? CanChange = null)`.
  - `public sealed record SettingCanChangeDto(bool Standard, bool? Scope)`. `Scope` is null when no visible scope was asked about or the setting has no such level.
  - `SettingDto` gains `TopicDto Topic` after `Owner` and `SettingCanChangeDto CanChange` at the end.

- [ ] **Step 1: Write the failing tests**
  - `List_Declared_ReturnsValueRangeAndRule`: also assert `topic.id` is `test`, `canChange.standard` is true and `canChange.scope` is null.
  - `List_Topic_KeepsOnlyThatTopic`: `{ topic = "test" }` gives exactly `test.limit`, `test.window`.
  - `List_UnknownTopic_ListsTheTopics`: 422, field `topic`, code `topic.unknown`.
  - `List_TopicOfRulesOnly_IsEmpty`: `{ topic = "users" }` succeeds with an empty list.
  - `List_MemberWithOwnTeam_CanChangeScopeOnly`: member, team visible and changeable, `{ level = "team", scopeId }`: `test.limit` has `standard` false and `scope` true; `test.window` has both false.
  - `List_MemberWithOtherTeam_CannotChangeScope`: team visible but not changeable: `test.limit` has `scope` false and still shows its value.
  - `List_CanChange_FiltersBothWays`: for that first member, `canChange = true` contains `test.limit` and not `test.window`; `canChange = false` the reverse.
  - `List_WithoutSettingsChange_CanChangeNothing`: a viewer who asks for a visible, changeable team has `standard` false and `scope` false for `test.limit`, although a viewer holds `rules.read`.
  - `List_ManySettings_AsksTheScopeOnce`: `Teams.Checks` rises by 1 for `IsVisible`, and a new counter `ChangeChecks` by 1 for `MayChange`.
- [ ] **Step 2: Run** `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~ListSettingsTests"`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement.** The caller may change a value when they hold `settings.change` **and** the setting's permission **and**, for a scope, `MayChange`. Ask `MayChange` once per call and share the permission logic with `CheckChange` in `SettingLookup`, so the list and the actions cannot disagree. `canChange: true` keeps a setting when `Standard` or `Scope` is true; `false` keeps the others. Extend the description: `topic and canChange narrow the list; each setting's canChange says whether you may change its standard value and that of the given scope.`
- [ ] **Step 4: Run** the filter again. Expected: PASS.
- [ ] **Step 5: Commit** `feat(settings): filter list_settings by topic and by what the caller may change`.

---

### Task 5: The web pages

**Files:**
- Regenerate: `src/web/openapi.json`, `src/web/src/api/schema.d.ts`
- Modify: `src/web/src/pages/rules-page.tsx`, `src/web/src/pages/settings-page.tsx`, `src/web/src/pages/project-detail-page.tsx`, `src/web/src/lib/labels.ts`
- Modify: `src/web/e2e/fixtures.ts`, and every mocked rule or setting that `npm run typecheck` names
- Test: `src/web/e2e/lists.spec.ts`, `src/web/e2e/settings.spec.ts`, `src/web/e2e/projects.spec.ts`

**Interfaces:**
- Consumes: `topic`, `concernsMe` of `list_rules`; `topic`, `canChange` of `list_settings`.
- Produces: `topicFilter<T extends { topic: { id: string; label: string } }>(rows: T[]): ListFilter<T>` in `src/web/src/lib/labels.ts`, with one option per topic in the rows, sorted by label.

Both lists load in full, so the pages filter in the browser with `<ListView>` and send no filter to the server.

- [ ] **Step 1: Regenerate the client**: `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web`. Expected: `git diff` shows only the fields and error codes of Tasks 2 to 4.
- [ ] **Step 2: Write the failing browser tests**
  - `lists.spec.ts`, `the rules page filters by topic, source and what concerns me`: with 11 rules, one of topic Users that concerns the user, choosing Topic "Users" leaves one row and puts `topic=users` in the address. Choosing Source "Law" leaves only rules with a **binding** law source. Choosing "Concerns me" leaves only rules with `concernsMe`.
  - `settings.spec.ts`, `the settings page filters by topic and by what I may change`: with 11 settings, "You can change" leaves only those with `canChange.standard`.
  - `settings.spec.ts`, `a member cannot change a standard value they have no permission for`: `canChange: { standard: false, scope: null }`, permissions including `settings.change`; the menu has no "Change" and no "Withdraw", and still has the history item.
  - `projects.spec.ts`, `the open-task limit shows only when the server allows it`: `list_settings` answers for the project with `canChange.scope` true, then false; the menu item "Open-task limit" is there, then absent. "Use the standard open-task limit" follows the same rule.
- [ ] **Step 3: Run** `npm run test:e2e -- lists.spec.ts settings.spec.ts projects.spec.ts` in `src/web`. Expected: the new tests FAIL.
- [ ] **Step 4: Implement.**
  - Rules page: filters Topic, If broken, Source, Concerns me (`yes`: "Concerns me", `no`: "Does not"), In force. The Source options are Law, Regulation, Authority decision, Industry code, Contract, Internal decision; reuse the labels that `RuleSources` shows.
  - Settings page: filters Topic and "You can change" (`yes`: "You can change", `no`: "Only others can"). Both pages show the topic as muted text under the name. `RowActions` uses `setting.canChange.standard` instead of `can('settings.manage')`.
  - Project page: read `settingList({ level: 'project', scopeId: id })`, only with `settings.read`, and show the two limit items when the row `project.open_task_limit` has `canChange.scope`. While it loads or when it fails, leave them out.
  - `fixtures.ts`: `list_settings: []` in `byThemselves`, and `settings.change` in alice's permissions.
- [ ] **Step 5: Run** the command of Step 3, then `npm run typecheck`, `npm run lint` and `npm run test`. Expected: PASS.
- [ ] **Step 6: Commit** `feat(web): filter rules and settings, and offer only the changes you may make`.

---

### Task 6: Documentation and the final check

**Files:**
- Modify: `AGENTS.md`, `.claude/skills/add-setting/SKILL.md`, `.claude/skills/add-business-rule/SKILL.md`, `.claude/skills/add-access-groups/SKILL.md`, `.claude/skills/remove-example/SKILL.md`
- Modify: `docs/superpowers/specs/2026-12-20-runtime-settings-design.md` (one line that points here for permissions)

- [ ] **Step 1: `AGENTS.md`.**
  - "Business rules": a rule also has a topic, declared in `<Aggregate>Topics.cs`; name the four filters.
  - "Settings": the topic; the two permissions with their default; `settings.change` as the entry permission; `MayChange`; `canChange`; and that reading is not limited per setting. Replace "all with `settings.manage`".
- [ ] **Step 2: Skills.**
  - `add-setting`: Step 1 gains `Topic` and the two permissions, Step 2 gains `MayChange` with the warning that seeing a scope does not mean being allowed to change it. A role that gets a setting's permission also needs `settings.change`.
  - `add-business-rule`: the topic.
  - `add-access-groups`: `MayChange` beside `IsVisible`.
  - `remove-example`: `ProjectTopics.cs` goes with the Domain folder. Walk through its steps on paper and correct any count or test name this plan changed, such as the expected names in `ListSettingsTests`.
- [ ] **Step 3: Run** `scripts/verify.sh`. Expected: `VERIFY OK`.
- [ ] **Step 4: Commit** `docs: describe topics and who may change a setting`.
