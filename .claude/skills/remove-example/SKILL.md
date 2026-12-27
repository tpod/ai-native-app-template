---
name: remove-example
description: Use when deleting the Projects/Tasks example feature from a fresh clone of the template, so only the framework remains and scripts/verify.sh still prints VERIFY OK.
---

# Remove the Projects example

Deletes the example aggregate (Projects with Tasks) from domain, Api, data, migrations, tests and web, and leaves the framework green. Run it before building your own features, on a clean working tree:

```bash
git status --short          # must print nothing
dotnet tool restore         # installs dotnet-ef from .config/dotnet-tools.json
```

Run every command from the repo root unless the step says otherwise. Follow the steps in order; step 5 needs steps 2 and 3, because dotnet-ef builds the Api.

## What the example touches

| Area | Path | Action |
|---|---|---|
| Domain | `src/AppTemplate.Domain/Projects/` | delete |
| Api features | `src/AppTemplate.Api/Features/Projects/` | delete |
| EF configuration (`ProjectConfiguration` and `TaskItemConfiguration`) | `src/AppTemplate.Api/Data/ProjectConfiguration.cs` | delete |
| DbContext (`Projects` DbSet, VO convention anchor) | `src/AppTemplate.Api/Data/AppDbContext.cs` | edit (step 2) |
| Migrations | `src/AppTemplate.Api/Data/Migrations/` | delete and re-add `InitialCreate` (step 5) |
| Feature tests | `tests/AppTemplate.Api.Tests/Features/Projects/` | delete |
| Domain tests | `tests/AppTemplate.Api.Tests/Domain/ProjectNameTests.cs`, `tests/AppTemplate.Api.Tests/Domain/ProjectTests.cs`, `tests/AppTemplate.Api.Tests/Domain/TaskTitleTests.cs` | delete |
| Postgres tests that use Projects | `tests/AppTemplate.Api.PostgresTests/ConcurrencyTokenTests.cs`, `tests/AppTemplate.Api.PostgresTests/OutboxClaimTests.cs`, `tests/AppTemplate.Api.PostgresTests/ProjectNamesTests.cs`, `tests/AppTemplate.Api.PostgresTests/ProjectRecorder.cs`, `tests/AppTemplate.Api.PostgresTests/WebhookDeliveryTests.cs`, `tests/AppTemplate.Api.PostgresTests/WebhookIsolationTests.cs` | delete; `MigrationTests.cs` stays (step 1) |
| Persistence tests | `tests/AppTemplate.Api.Tests/Data/PersistenceTests.cs` | keep only the pending-model check (step 3) |
| Architecture guard that needs case-insensitive text | `tests/AppTemplate.Architecture.Tests/ProviderModelTests.cs` | no change; it checks the name of a user (step 4) |
| Server-side lists (`ListDefinition`, `ListInputValidator`) | `src/AppTemplate.Api/Actions/Lists/`, `src/AppTemplate.Api/Data/TextSearch.cs`, `tests/AppTemplate.Api.Tests/Lists/`, `tests/AppTemplate.Api.Tests/Fixtures/Lists/`, `tests/AppTemplate.Api.PostgresTests/ServerSideListTests.cs` | keep; framework, tested on its own fixture and `list_users` |
| Business history (`History` table, `get_history`, `list_activity`, `<HistoryButton>`, the `/activity` page) | `src/AppTemplate.Api/Data/HistoryEntry*.cs`, `src/AppTemplate.Api/Features/History/`, `tests/AppTemplate.Api.Tests/Features/History/`, `src/web/src/components/history-*.tsx`, `src/web/src/lib/history-item.tsx`, `src/web/src/components/recent-changes.tsx`, `src/web/src/pages/activity-page.tsx`, `src/web/e2e/activity.spec.ts` | keep; framework, tested on the Notes fixture |
| Outbox (`OutboxDeliveries` table, `list_outbox_deliveries`) | `src/AppTemplate.Api/Actions/Outbox/`, `src/AppTemplate.Api/Features/Outbox/`, `tests/AppTemplate.Api.Tests/Outbox/` | keep; framework, tested on the Notes fixture |
| Webhooks (`WebhookSubscriptions` table, four operations) | `src/AppTemplate.Domain/Webhooks/`, `src/AppTemplate.Api/Actions/Webhooks/`, `src/AppTemplate.Api/Features/Webhooks/`, `tests/AppTemplate.Api.Tests/Webhooks/`, `tests/AppTemplate.Api.Tests/Features/Webhooks/` | keep; a framework aggregate, off until a host is allowed |
| Business rules (`RuleOverrides` table, `list_rules`, `check_rules`, the `/rules` page) | `src/AppTemplate.Domain/Common/Rules/`, `src/AppTemplate.Api/Features/Rules/`, `src/AppTemplate.Api/Data/Rule*.cs`, `tests/AppTemplate.Api.Tests/Rules/`, `tests/AppTemplate.Api.Tests/Features/Rules/`, `src/web/src/components/rule-*.tsx`, `src/web/src/pages/rules-page.tsx` | keep; framework, tested on the Notes fixture |
| Users (`Users`, `UserLogins` and `UserRoles` tables, four operations, the `/admin/users` page) | `src/AppTemplate.Domain/Users/`, `src/AppTemplate.Api/Features/Users/`, `src/AppTemplate.Api/Data/User*.cs`, `tests/AppTemplate.Api.Tests/Features/Users/`, `src/web/src/pages/users-page.tsx` | keep; framework |
| Auth (sign-in, session, scopes, the dev sign-in) | `src/AppTemplate.Api/Auth/`, `tests/AppTemplate.Api.Tests/Auth/`, `src/web/src/api/session.ts` | keep; framework |
| Live updates (`GET /api/changes`, `<LiveUpdates>`) | `src/AppTemplate.Api/Actions/LiveUpdates/`, `src/AppTemplate.Api/Data/ChangeFeedStore.cs`, `tests/AppTemplate.Api.Tests/LiveUpdates/`, `tests/AppTemplate.Api.PostgresTests/ChangeFeed*.cs`, `src/web/src/components/live-updates.tsx`, `src/web/src/lib/live-updates*.ts`, `src/web/src/lib/background*.ts`, `src/web/src/lib/refetch*.ts` | keep; framework, tested on the Notes fixture and Users |
| Runtime settings (`SettingRecords` and `SettingEntries` tables, five operations, the `/settings` page) | `src/AppTemplate.Domain/Common/Settings/`, `src/AppTemplate.Domain/Settings/`, `src/AppTemplate.Api/Settings/`, `src/AppTemplate.Api/Features/Settings/`, `tests/AppTemplate.Api.Tests/Settings/`, `tests/AppTemplate.Api.Tests/Features/Settings/`, `src/web/src/pages/settings-page.tsx`, `src/web/src/lib/setting-items.tsx`, `src/web/e2e/settings.spec.ts`, `src/web/e2e/setting-mocks.ts` | keep; framework, tested on `TestSettings`. The example's own setting, its `project` level, its preview sentence and the rule `project.open_tasks_cap` go with the Projects folders; four tests that use them change (step 1) |
| Access groups (`IAccessGrouped`, `VisibleTo`) | `src/AppTemplate.Domain/Common/`, `src/AppTemplate.Api/Data/AccessGroupMapping.cs`, `tests/AppTemplate.Api.PostgresTests/VisibleToTests.cs` | keep; framework |
| What the roles may do with Projects | `src/AppTemplate.Api/Auth/RolePermissions.cs` | edit (step 2) |
| OpenAPI snapshot | `src/web/openapi.json` | regenerate (step 6) |
| Generated client | `src/web/src/api/schema.d.ts` | regenerate (step 7) |
| Pages and their menu items | `src/web/src/pages/projects-page.tsx`, `src/web/src/pages/project-detail-page.tsx`, `src/web/src/lib/project-items.tsx` | delete; add a placeholder page (step 8) |
| Query definitions of those pages | `src/web/src/api/project-queries.ts`, `src/web/src/api/project-queries.test.ts` | delete |
| Client cache and prefetching | `src/web/src/api/queries*.ts`, `src/web/src/components/cache-provider.tsx`, `src/web/src/hooks/use-list-prefetch.ts`, `src/web/src/lib/cache-*.ts`, `src/web/src/lib/freshness*.ts`, `src/web/src/lib/prefetch*.ts`, `src/web/src/lib/recent*.ts`, `src/web/src/lib/row-intent*.ts` | keep; framework |
| Encrypted store of the browser | `src/web/src/lib/entry-db.ts`, `src/web/src/lib/memory-entry-db.ts`, `src/web/src/lib/page-store*.ts`, `src/web/src/lib/stored-*.ts`, `src/web/src/components/stored-note.tsx`, `src/web/e2e/stored-pages.spec.ts` | keep; framework |
| Browser tests of those pages | `src/web/e2e/projects.spec.ts` | delete; the other files in `src/web/e2e/` stay, `src/web/e2e/fixtures.ts` with one line less (step 8) |
| Routes and the sidebar's Projects link | `src/web/src/main.tsx`, `src/web/src/lib/nav.ts`, `src/web/src/lib/nav.test.ts` | edit (step 8) |
| Words for the example's fields and records | `src/web/src/lib/change-labels.ts`, `src/web/src/lib/records.ts` | edit (step 8) |
| Docs | `AGENTS.md` | edit two lines (step 9) |

No change is needed in the webhooks page (`src/web/src/pages/webhooks-page.tsx`), `src/AppTemplate.Api/Program.cs`, `src/AppTemplate.AppHost/AppHost.cs`, or the framework tests (`Actions/`, `Mcp/`, `OpenApi/`, `Telemetry/`, `Http/`), which use the Notes fixture. `tests/AppTemplate.Api.Tests/Http/SpaFallbackTests.cs` and `tests/AppTemplate.Api.Tests/Domain/AppErrorTests.cs` contain the strings `/projects/123` and `project_name.empty` as plain test data; leave them.

## 1. Delete the example files

```bash
git rm -r -q src/AppTemplate.Domain/Projects src/AppTemplate.Api/Features/Projects src/AppTemplate.Api/Data/ProjectConfiguration.cs
git rm -r -q tests/AppTemplate.Api.Tests/Features/Projects tests/AppTemplate.Api.Tests/Domain/ProjectNameTests.cs tests/AppTemplate.Api.Tests/Domain/ProjectTests.cs tests/AppTemplate.Api.Tests/Domain/TaskTitleTests.cs
git rm -r -q src/web/src/pages/projects-page.tsx src/web/src/pages/project-detail-page.tsx src/web/src/lib/project-items.tsx src/web/e2e/projects.spec.ts
git rm -q src/web/src/api/project-queries.ts src/web/src/api/project-queries.test.ts
git rm -r -q src/AppTemplate.Api/Data/Migrations
git rm -q tests/AppTemplate.Api.PostgresTests/ConcurrencyTokenTests.cs tests/AppTemplate.Api.PostgresTests/OutboxClaimTests.cs tests/AppTemplate.Api.PostgresTests/ProjectNamesTests.cs tests/AppTemplate.Api.PostgresTests/ProjectRecorder.cs tests/AppTemplate.Api.PostgresTests/WebhookDeliveryTests.cs tests/AppTemplate.Api.PostgresTests/WebhookIsolationTests.cs
```

The deleted Postgres tests drive the outbox claim, webhooks and concurrency tokens through Projects. They are the only tests of `FOR UPDATE SKIP LOCKED`, so restore them from Git history and point them at your own aggregate once you have one.

The settings tests use the example's setting `project.open_task_limit` in four places:

```bash
git rm -q tests/AppTemplate.Api.PostgresTests/SettingConcurrencyTests.cs
```

Then delete the test `Preview_LowerLimit_SummaryNamesAffectedProjects` from `tests/AppTemplate.Api.Tests/Features/Settings/ChangeSettingTests.cs` and `List_OpenTasksLimit_ShowsValueInForce` from `tests/AppTemplate.Api.Tests/Features/Rules/ListRulesTests.cs`, and drop `"project.open_task_limit", ` from the expected names in `tests/AppTemplate.Api.Tests/Features/Settings/ListSettingsTests.cs`. `SettingConcurrencyTests` is the only test of two first changes racing on Postgres: restore it for a setting level of your own once you have one.

## 2. Edit `src/AppTemplate.Api/Data/AppDbContext.cs`

Three changes:

1. Replace `using AppTemplate.Domain.Projects;` with `using AppTemplate.Domain.Common;`.
2. Delete the line `public DbSet<Project> Projects => Set<Project>();` and the blank line after it.
3. In `ConfigureConventions`, replace `typeof(Project).Assembly` with `typeof(IAggregateRoot).Assembly`. It must still point at the Domain assembly, so VOs you add later are mapped by convention.

Then take `"projects.read"` and `"projects.write"` out of both rows in `src/AppTemplate.Api/Auth/RolePermissions.cs`. `RolePermissions_Table_NamesOnlyKnownPermissions` fails while a role has a permission that nothing declares. `member` then differs from `viewer` only by `settings.change`, which changes nothing until a setting names a permission that members hold.

## 3. Replace `tests/AppTemplate.Api.Tests/Data/PersistenceTests.cs`

Its other tests exercise `Project`. Keep only the check that the migrations match the model. Write the whole file as:

```csharp
using AppTemplate.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AppTemplate.Api.Tests.Data;

public sealed class PersistenceTests
{
    [Fact]
    public async Task Model_AfterMigrations_HasNoPendingChanges()
    {
        using var db = new SqliteTestDatabase();
        await using var c = db.NewContext();
        c.Database.HasPendingModelChanges().ShouldBeFalse();
        await Task.CompletedTask;
    }
}
```

## 4. Nothing to do for the architecture guards

Seventeen guards assert that the collection they check is non-empty, so an empty loop cannot pass vacuously. They skip themselves while there is nothing to check, and they re-enable automatically. Do not edit them. The conditions live in `tests/AppTemplate.Architecture.Tests/GuardConditions.cs`:

| Guard | Runs when |
|---|---|
| `DomainEntities_HaveNoPublicSetters`, `ValueObjects_AreSealedWithoutPublicParameterizedConstructors`, `AggregateRoots_VersionIsConcurrencyToken`, `AggregateRoots_AllDeclareWellFormedReadPermission`, `DomainEvents_AllHaveEventAttribute`, `EventNames_AreUniqueAndWellFormed` | the Domain assembly has a concrete subclass of `AggregateRoot<>` (`DomainHasAggregate`) |
| `CaseInsensitiveText_IsMappedOnBothProviders` | a property in the model uses `IsCaseInsensitive()` (`ModelHasCaseInsensitiveText`) |
| `Registry_ApiAssembly_BuildsWithoutViolations`, `EveryAction_HasMatchingTestsClass`, `EveryAction_HasCoversForHappyPathEachErrorAndStale` | the Api assembly has a type marked `[Action]` or `[Query]` (`ApiHasActions`) |
| `BusinessRules_AreCompleteAndSourced`, `BusinessRuleIds_AreUniqueAndNoErrorCode`, `BusinessRules_EachGuardAnAction` | a Domain class declares a business rule as a static field (`DomainHasRules`) |
| `SettingNames_AreUniqueAndWellFormed`, `SettingDefaults_AreInsideRangeAndRoundTrip`, `SettingLevels_DoNotListStandard`, `SettingPermissions_AreWellFormed` | a Domain class declares a setting as a static field (`DomainHasSettings`) |

After this skill, only the four guards of settings are skipped, until you declare a setting. The others pass on the framework's webhook and user aggregates, their operations, the case-insensitive name of a user and the rules in `src/AppTemplate.Domain/Users/UserRules.cs`.

## 5. Re-add the `InitialCreate` migration

```bash
dotnet build AppTemplate.slnx
scripts/add-migration.sh InitialCreate
```

The build must report `0 Warning(s)` and `0 Error(s)`; it also proves steps 2 to 4 compile. Do not skip it: in a fresh clone the projects are not restored yet, and dotnet-ef then fails with `NETSDK1004: Assets file … project.assets.json not found`.

Expected from dotnet-ef, once per provider: `Build succeeded.` then `Done.`. Each of `src/AppTemplate.Api/Data/Migrations/Postgres/` and `src/AppTemplate.Api/Data/Migrations/Sqlite/` gets three new files (`<timestamp>_InitialCreate.cs`, its `.Designer.cs` and `PostgresAppDbContextModelSnapshot.cs` or `SqliteAppDbContextModelSnapshot.cs`). `Up` creates only the framework tables `History`, `OutboxDeliveries`, `RuleOverrides`, `UserLogins`, `UserRoles`, `Users` and `WebhookSubscriptions`. That is correct: the first aggregate's tables come with your first aggregate's migration.

## 6. Regenerate the OpenAPI snapshot

```bash
scripts/update-openapi.sh
```

Expected: the test run passes, and `src/web/openapi.json` has 20 paths left: `/api/auth/session`, `/api/auth/sign-out`, `/api/queries/check_rules`, `/api/queries/get_history`, `/api/queries/list_activity`, `/api/queries/list_outbox_deliveries`, `/api/queries/list_rules`, `/api/queries/list_users`, `/api/queries/list_webhook_events`, `/api/queries/list_webhook_subscriptions`, and `/api/actions/…` with its `/preview` for `create_webhook_subscription`, `delete_webhook_subscription`, `grant_role`, `register_user` and `revoke_role`.

## 7. Regenerate the TypeScript client

```bash
cd src/web && npm run gen:api
```

`src/web/src/api/schema.d.ts` now declares only those operations. Run `npm ci` in `src/web` first if its node_modules folder is missing.

## 8. Fix the web app

`npm run typecheck` in `src/web` now fails in `src/web/src/main.tsx` (missing pages). Make these changes. The shared components (`list-view.tsx`, `action-menu.tsx`, `preview-confirm-dialog.tsx`, `form-dialog.tsx`, `history-*.tsx` and the others in `src/web/src/components/`) need none: the operations they use are still in the schema, and the users, rules and webhooks pages still use them.

**8a. Create `home-page.tsx` in `src/web/src/pages/`**:

```tsx
import { PageHeader } from '@/components/page-header'
import { usePageTitle } from '@/hooks/use-page-title'

export default function HomePage() {
  usePageTitle('Home')
  return <PageHeader title="Home" description="No features yet. Add an aggregate, its actions and a page for them." />
}
```

**8b. Edit `src/web/src/main.tsx`.** Replace the two imports

```tsx
import ProjectDetailPage from '@/pages/project-detail-page'
import ProjectsPage from '@/pages/projects-page'
```

with `import HomePage from '@/pages/home-page'`. Then replace the two routes

```tsx
                  <Route
                    index
                    element={
                      <RequirePermission permission="projects.read">
                        <ProjectsPage />
                      </RequirePermission>
                    }
                  />
                  <Route
                    path="projects/:id"
                    element={
                      <RequirePermission permission="projects.read">
                        <ProjectDetailPage />
                      </RequirePermission>
                    }
                  />
```

with `<Route index element={<HomePage />} />`, keeping the 18-space indentation. The home page needs no permission. Keep the `activity`, `rules`, `admin/webhooks` and `admin/users` routes and their imports.

**8c. Edit `src/web/src/lib/nav.ts`.** Delete the entry with `label: 'Projects'` from `navItems`, `FolderIcon` from the import, and the import of `projectList`. The app name in the sidebar already links to the home page. Then delete the tests `finds the page of a project` and `is the query that the projects page runs`, each with the comment above it, and the import of `projectList` from `src/web/src/lib/nav.test.ts`. Last, delete the line `list_projects: pageOf([]),` from `byThemselves` in `src/web/e2e/fixtures.ts`, the `TaskItem` line from `src/web/src/lib/change-labels.ts` and the `Project` line from `src/web/src/lib/records.ts`.

**8d. Check the home page in both themes.** Every page gets a browser test. Add this test inside the `for (const colorScheme …)` block of `src/web/e2e/accessibility.spec.ts`, next to the others:

```ts
    test('home', async ({ page }) => {
      await check(page, '/', 'No features yet.')
    })
```

Check the web app:

```bash
cd src/web && npm run typecheck && npm run lint
```

Both must exit 0. Step 10 runs the unit and browser tests.

## 9. Update `AGENTS.md`

1. In the architecture map, delete the line `    Projects/                   # the example aggregate (remove with skill:remove-example)`.
2. Under "Errors", replace "See `src/AppTemplate.Domain/Projects/ProjectErrors.cs`." with "See `src/AppTemplate.Domain/Common/ValidationFailed.cs`.".

The other Projects names in `AGENTS.md` and in `.claude/rules/` (`rename_project`, `ProjectName.Create`, `project.name_taken`) are illustrations of the patterns and stay valid as such. `git grep -n -i project -- AGENTS.md .claude/rules` lists them; rewrite them for your own aggregate when you have one.

The skills in `.claude/skills/` keep the Projects files as their worked examples. `SkillLintTests` stops checking those paths once `src/AppTemplate.Domain/Projects` is gone, and `skill:add-action` explains how to read them from Git history.

## 10. Verify

```bash
scripts/verify.sh
```

It must end with `VERIFY OK`. The `dotnet test` step reports no failures and skips only the four guards of settings (step 4).

Commit, for example: `git add -A && git commit -m "refactor!: remove the Projects example"`.

Next: `skill:add-aggregate` for your first aggregate. History picks up its events on its own; webhooks pick up those that implement `IWebhookEvent`.
