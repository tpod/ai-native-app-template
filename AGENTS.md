# AGENTS.md

## What this is

A full-stack .NET 10 + React app template built for two kinds of agent:

- **Coding agents** (you, reading this) build features. Read this file first; it wins over any plugin or kit advice.
- **Runtime agents** use the running app through its MCP server. Every action you add is an MCP tool for them.

One `[Action]` or `[Query]` class defines a feature once. The action registry turns it into HTTP endpoints, MCP tools, OpenAPI operations and a preview → confirm → execute flow. Procedures live in skills, linked as `skill:<name>`.

## Architecture map

```
AppTemplate.slnx
Directory.Build.props / Directory.Packages.props   # net10.0, warnings as errors, central package versions
AGENTS.md  CLAUDE.md  .mcp.json  .claude/{settings.json,rules/,skills/}
scripts/verify.sh  scripts/update-openapi.sh  scripts/rename.sh  scripts/remove-example.sh
.github/workflows/ci.yml                           # runs scripts/verify.sh on pull requests and main
.github/workflows/dependabot-auto-merge.yml        # merges safe Dependabot groups once CI passes
src/
  AppTemplate.AppHost/          # Aspire: Postgres appdb (Podman), api, Vite web
  AppTemplate.ServiceDefaults/  # OpenTelemetry, health checks, resilience
  AppTemplate.Domain/           # aggregates, entities, value objects, errors, events. References only OneOf
    Common/                     # AggregateRoot, AppError, ErrorAttribute, IValueObject, IDomainEvent, ValidationFailed
    Common/Rules/               # business rules: HardRule, SoftRule, RuleSource, RuleCheck, RuleBlocked
    Common/Settings/            # runtime settings: Setting<T>, SettingBound, SettingLevel, SettingValue<T>
    Common/Scheduling/          # planned runs: ScheduleGroup, OnPause and their events
    Buildings/ Homes/ Contractors/ Repairs/ WorkOrders/   # the housing example: repairs in England (example:line)
    Agents/                     # AgentConnection: an agent that a user connected, and what it may do (framework; stays)
    Scheduling/                 # ScheduleGroupState: the emergency stop of a group of planned runs (framework; stays)
    Settings/                   # SettingRecord: the stored, dated values of one setting and scope (framework; stays)
    Users/                      # users, their sign-in identities and their roles (framework; stays)
    Webhooks/                   # webhook subscriptions (framework; stays)
  AppTemplate.Api/
    Actions/                    # framework: registry, pipeline, preview token, validation bridge, Http/, Lists/, Telemetry/, LiveUpdates/
    Auth/                       # sign-in and session, scopes, the role table; Agents/ signs in connected agents; Dev/ is the development sign-in
    Features/<Aggregate>/       # one file per action or query, plus <Aggregate>Validators.cs
    Features/Agents/            # connect, limit, disconnect and list a user's agents
    Features/History/           # get_history: one record's history and why; get_history_chain: what one change set off; list_activity: the newest changes
    Features/Rules/             # list_rules: the business rule catalogue; check_rules: what applies now
    Features/Scheduling/        # list, cancel, move and retry planned runs; pause a record; stop a group; the worker's flag_scheduled_run
    Features/Settings/          # change, reset, withdraw and list settings; seed_setting stores declared defaults
    DemoData/                   # the demo data command, Development only: runs the steps of each IDemoData through actions
    Settings/                   # SettingReader (ctx.Settings), the catalogue, level scopes, the startup seeder
    Features/Users/             # register and list users, grant and revoke roles
    Features/Webhooks/          # create, delete and list webhook subscriptions
    Data/                       # AppDbContext, EF configurations, ValueObjectConventions, Migrations/
    Mcp/                        # MCP wiring and server instructions; tools are generated from the registry
  web/                          # React + Vite + TypeScript, Tailwind v4, shadcn/ui, TanStack Query + Table
tests/
  AppTemplate.Api.Tests/        # WebApplicationFactory integration tests (HTTP + MCP)
    Infrastructure/             # ApiFactory, ApiTestBase, ApiResponseShouldly, CoversAttribute
    Fixtures/Notes/             # fixture_* actions for framework tests; Fixtures/Lists/ for paged lists
    Features/<Aggregate>/       # one {ActionClass}Tests per action
  AppTemplate.Api.PostgresTests/   # provider behaviour on real Postgres (Testcontainers on Podman)
  AppTemplate.Architecture.Tests/  # layering, banned types, error codes, [Covers] coverage, provider models
```

## Golden rules

1. **Define each action once** with `[Action("snake_name", "description", Permission = "<area>.<verb>")]` + `IMutation<TInput, TAggregate>`, or `[Query(...)]` + `IQuery<TInput, TOutput>`, in `src/AppTemplate.Api/Features/<Aggregate>/`. `Permission` is required: the app does not start without it (see "Auth"). The OneOf error arguments of `Load`/`Apply`/`Run` are the declared error codes. Names never start with `preview_`, which is reserved for the generated preview tools. Recipe: `skill:add-action`.
2. **OneOf only.** Domain methods and actions return `OneOf<…>`. Never introduce a C# `Result`/`Result<T>` type.
3. **Value objects own their rules.** Private constructor, `static Create(...)` returning `OneOf<TVo, ValidationError>`. Single-value VOs implement `IValueObject<TSelf, TValue>` and are mapped by convention (`ValueObjectConventions`). See `skill:domain-modeling`.
4. **Every action gets a `{ActionClass}Tests` class with `[Covers]`** for the happy path, each error code and, for mutations, the stale case. See `skill:tdd`.
5. **Never hand-write endpoints or MCP tools** for actions. No controllers, `MapPost`, `IEndpointGroup` or `[McpServerTool]`. `/mcp`, `/api/auth/*` and `/api/changes` are framework code, not examples to follow.
6. **No provider-specific SQL in domain or feature code.** Provider details stay in `src/AppTemplate.Api/Data`. See `skill:ef-core`.
7. **Validation never throws.** FluentValidation `AbstractValidator<TInput>` in the Api, using `RuleFor(x => x.Name).MustBeValid(BuildingName.Create)`, `.WithSuggestion("…")` and `.WithErrorCode("…")`. Never `ValidateAndThrow` or `ValidationException`.
8. **Behavior lives on the aggregate.** No public setters. Actions load data, including DB-dependent checks such as uniqueness, and pass it into the domain method. Every method that changes state raises a domain event with `[Event("<aggregate>.<verb>", 1)]`; a change without one fails as `internal.unexpected`. Every aggregate root names who may read it with `[ReadPermission("<area>.read")]`.
9. **Changing an action's input, output or error codes changes an MCP contract.** Follow `skill:change-action-contract`.
10. **Every state change goes through an action.** Imports, scheduled jobs and admin tasks call an action through `ActionRunner`, with a `Cause` (see "History"). They never change aggregates or call `SaveChanges` themselves. This is what keeps history, validation, stale checks and telemetry complete. A new project containing state-changing code must be added to `StateChangeTests`.
11. **A business rule is declared once, with its source.** When someone outside the code decided it, it is a `HardRule` (blocks) or `SoftRule` (warns) in `<Aggregate>Rules.cs`, enforced by the aggregate and listed by the action. See "Business rules" and `skill:add-business-rule`.

`tests/AppTemplate.Architecture.Tests` enforces these mechanically. It bans `ValidationException`, Mediator, MediatR, any `Result`/`Result<T>` type (including `OneOf.Types.Result`) and the EF InMemory provider. It also requires `IAggregateRoot.Version` to be a concurrency token, and checks layering, error codes, `[Event]` names, `[Covers]` coverage, that every business rule has a source and guards an action (`BusinessRuleTests`), that every aggregate root has a `[ReadPermission]` and the role table names only known permissions (`PermissionTests`), and that only `ActionPipeline` saves (`StateChangeTests`).

**Test rules** (details in `.claude/rules/testing.md`):

- Mark coverage with `[Covers("rename_building", "building.name_taken")]` or `[Covers("rename_building", Case.HappyPath)]` / `Case.Stale`. `Case` is globally aliased in `tests/AppTemplate.Api.Tests/GlobalUsings.cs` (Shouldly has its own `Case`).
- `CoverageTests` fails unless every action has HappyPath, every declared error code (including `validation.failed` when a validator exists), every business rule by its id and, for mutations, Stale.
- Shouldly only, names `Method_State_Expected`, and pass `TestContext.Current.CancellationToken` where the analyzer asks.
- Tests run as an administrator. To test who may call, use `Factory.CreateUser(name, roles)` or `Factory.SetRoles`, then `SignInAs(userId, scopes)` or `SignOut()`.
- Framework tests (`Actions/`, `Mcp/`, `OpenApi/`, `Telemetry/`, `Http/`, `Infrastructure/`) use only the `fixture_*` Note actions in `tests/AppTemplate.Api.Tests/Fixtures/Notes`, those of server-side lists (`Lists/`) the ones in `Fixtures/Lists`, and they never reference an example. Register fixtures through `ActionRegistryOptions.Types` (`NoteFixture.Register`; a list test calls `PageNotesFixture.Register` from `ConfigureServices`), never by scanning the Api.Tests assembly: it holds deliberately invalid handlers.

## Adding a feature

Detail: `skill:add-action`. Write the tests first (`skill:tdd`).

1. Value object(s) in `src/AppTemplate.Domain/<Aggregate>/`: private constructor, `Create` returning OneOf.
2. Aggregate behavior returning OneOf, plus its `AppError` records with `[Error]`.
3. Validator in `<Aggregate>Validators.cs`: `MustBeValid(Vo.Create)` plus input-only rules.
4. The `[Action]` or `[Query]` class in `src/AppTemplate.Api/Features/<Aggregate>/`, with its `Permission`. Add a new permission to the roles that get it in `src/AppTemplate.Api/Auth/RolePermissions.cs`.
5. EF mapping in `src/AppTemplate.Api/Data/` and a migration (see Commands).
6. `{ActionClass}Tests` in `tests/AppTemplate.Api.Tests/Features/<Aggregate>/` with `[Covers]` for HappyPath, each error code and Stale.
7. `scripts/update-openapi.sh`, then `cd src/web && npm run gen:api`.
8. Optional UI: a page using `<ListView>`, `<ActionMenu>` and `<PreviewConfirmDialog>` (`skill:frontend-feature`).
9. `scripts/verify.sh` must print `VERIFY OK`.

Skill map:

| Task | Skill |
|---|---|
| Discover or model a domain before building it (EventStorming) | `skill:event-storming` |
| New action or query | `skill:add-action` |
| New aggregate root | `skill:add-aggregate` |
| Users may see only some records of a type (teams, customers) | `skill:add-access-groups` |
| Value objects, domain errors, events | `skill:domain-modeling` |
| Business rules with a source | `skill:add-business-rule` |
| A business value people change while the app runs (a limit, a number of days) | `skill:add-setting` |
| EF mapping, migrations | `skill:ef-core` |
| Tests first, `[Covers]` | `skill:tdd` |
| Change an action's input, output or error codes | `skill:change-action-contract` |
| UI page | `skill:frontend-feature` |
| Debug a failure | `skill:investigate` |
| Delete the housing example | `skill:remove-example` |
| Rename the template | `skill:rename-template` |

## Preview protocol

Every mutation is previewed first. Over MCP: `preview_<name>` → show the user `summary` and `changes` (and `warnings`) → get confirmation → `<name>` with the same input plus `previewToken`. Over HTTP: `POST /api/actions/<name>/preview`, then `POST /api/actions/<name>` with the input fields plus `previewToken`. Queries are `POST /api/queries/<name>` and need no preview.

MCP `structuredContent` is always a JSON object: a list result arrives as `{ "items": [...] }` and a scalar as `{ "value": x }`. HTTP returns the bare value.

- A preview saves nothing. The token binds the user, the input, the loaded aggregate versions and the change set, so another user's token gives `preview.token_mismatch`. It lasts 300 s by default (`PreviewLifetimeSeconds` on `[Action]`) and works once.
- `preview.stale` or `preview.expired` → call the preview again and show the new result. `details.reason` on stale is `version_changed`, `domain_error`, `changes_differ` or `concurrent_write`.
- `preview.already_executed` (a create whose id already exists) → don't retry; query to confirm.
- A no-op mutation previews empty `changes` and does not bump `Version`.
- An action whose decision rests on an aggregate it only reads calls `ctx.DependOn(aggregate)`. The save then checks that aggregate's `Version` too, and a write to it in between gives reason `concurrent_write`. `RevokeRole` does this for the administrator who stays.
- An action that changes a value its caller may not read calls `ctx.Withhold(entity, nameof(X.Field))`: the preview and the answer say that the field changes, with `withheld` for its values. It covers the changes only, so the raised event must not hold the value either.
- An action may change several aggregates in one execute (prefer one; use more only when one rule spans them). Each changed aggregate gets a new `Version` and must raise its own event, or the call fails as `internal.unexpected`. A change to a child entity counts against the root it belongs to.
- The UI follows the same flow through `<PreviewConfirmDialog>`.
- Execute answers with `aggregates`: the type, id and new version of each aggregate it changed.
- Execute accepts an optional `reason` (string, at most 500 characters) beside `previewToken`. It is stored in history and not bound by the token. An action with soft rules also accepts `acknowledgedRules` (see "Business rules"). No input record may declare a property named `reason` or `acknowledgedRules`.

## Lists

A list is **paged** when its number of rows grows with use: `list_buildings`, `list_users`. It loads **in full** only when code or a few administrator decisions bound it (`list_rules`, `list_settings`, `list_webhook_subscriptions`), and then returns a plain list. A **log** keeps a cursor (`get_history`, `list_activity`, `list_outbox_deliveries`), because new rows would shift every page. The code is in `src/AppTemplate.Api/Actions/Lists/`; `skill:add-action` has the recipe.

- **One definition.** A paged query is a normal `[Query]` with a static `ListDefinition` that declares its search columns, filters and sorts, and calls `ToPage`. The first sort is the default, and the id ends every sort, so rows with equal values keep one order across pages.
- **Input**: the record implements `IListInput<TSort>`, all optional: `page` (from 1), `pageSize` (25, at most 100), `search` (at most 200 characters), `sort`, `descending`, `includeCounts`, plus the list's own filters. A filter is a list of enum values, and a row matches any of them. The validator extends `ListInputValidator`; `PagedQueryRuleTests` checks that.
- **Output** is `Page<TRow>`: `items`, `total` (matching rows on all pages) and `counts`, null unless asked for. An option's count follows the search and the other filters but not its own filter: it says how many rows choosing it would give. A page beyond the last is empty and has the real `total`.
- **Access groups.** Pass `.VisibleTo(ctx)` as the source; items, total and counts all follow it.
- **Search** matches part of the text, ignores case and scans the table. SQLite, and a Postgres database with the `C` locale, ignore the case of ASCII letters only: `ång` does not find `Ångström` there. For a list with very many rows, add an index for it in `src/AppTemplate.Api/Data`.

## Auth

The sign-in provider answers *who is this*; the app answers *what may they do*. Users, roles and permissions live in the app's own code and database, so they work the same behind any provider.

- **Permissions** are declared on the action: `Permission = "<area>.<verb>"`. The pipeline checks it before it validates the input or loads anything, the same way on HTTP and MCP, and `tools/list` holds only the tools the caller may use. There is no separate list of permissions.
- **Roles** are the `Role` enum; `src/AppTemplate.Api/Auth/RolePermissions.cs` says what each may do. A user can have many roles and may do whatever any of them allows. `admin` has every permission and no row. Roles are read from the database on every call, so a change applies to the next one. To add a role: a `Role` member, a row in the table, the same member in `UserRoleFilter` (`src/AppTemplate.Api/Features/Users/ListUsers.cs`), and its name in `src/web/src/lib/roles.ts`.
- **Reading by type.** `get_history`, `list_activity` and `check_rules` take any aggregate, so they also need that root's `[ReadPermission]`. Without a type, `list_activity` shows the types the caller may read.
- **Access per record.** A permission is about a whole type. When users may see only some records of a type, its root implements `IAccessGrouped`: each record holds a set of `AccessGroups` (`team:7f3a…`), and a user who is in any of them, by `IAccessGroups`, may see it. A record shared with two teams holds both groups; a record with none is for administrators and the system only, who see every group. The aggregate replaces the list in its domain methods (share, unshare, move), each group once. Register one `IAccessGroups` singleton for the app; its `ChangedBy` names the aggregate types whose changes can alter memberships. The default puts nobody in any group, so until then only administrators see a grouped record.
  - Mutations: the pipeline checks every grouped record that an action loaded as a tracked entity, against the groups it had before the change, and answers `auth.record_forbidden` (403). It cannot see two things, so the action handles them. A lookup that projects, such as `BuildingLookup.FindNameHolder`, must not reveal a record of another group in its error. And a group that comes from the input, to create a record in, share it with or move it to, needs `ctx.Access.CanSeeGroup(group)`, or anyone can put records into any group, and a check that the group exists, because administrators pass the first one for any name.
  - A query filters itself with `.VisibleTo(ctx)`, or answers `AuthRecordForbidden` for one record. Nothing checks this for you, so each query over a grouped type gets a test with a user outside the group.
  - History keeps the groups a record had at each change. `get_history`, `list_activity` and `check_rules` follow the newest row, also for a deleted record: who may see that row may read the whole history, older rows included. While the newest row is from before the type was grouped, only administrators may. The next change of the record therefore opens its older rows to its groups. The change stream judges each row by itself, so it keeps rows from before the type was grouped to administrators.
  - `list_outbox_deliveries` ignores groups: it shows the type and id of every record. Give `outbox.read` only to roles that may know of all of them.
- **Scopes** limit what an agent may do for its user: `app.read` runs queries, `app.write` runs everything. A web session has both. A call needs the permission *and* the scope.
- **Errors**: `auth.required` (401), `auth.forbidden` (403; `details.permission` is the missing one), `auth.insufficient_scope` (403) and those of connected agents below. Any action can return them, so they are not declared per action and need no `[Covers]`, except where an action returns `AuthForbidden` itself, as `get_history` does.
- **The caller in a handler** is `ctx.User` (id, roles, scopes, and the limit of the agent that calls for them). Use it for a rule about who is calling, never to repeat the permission check. Ask what the call may do with `ctx.User.Can("x.read")`, never from the roles: an agent may do less than its user. It is null when the system calls.
- **`ActionRunner` runs as the system**: no user, every permission. An event handler or a job that acts for a person must decide itself whether that person may.
- **Users** are recognised by the provider's issuer and subject, never by name or email. First sign-in registers the user without roles. Administrators use `register_user`, `grant_role`, `revoke_role` and `list_users`, or the `/admin/users` page. The last administrator cannot lose that role, also when two administrators are revoked at the same moment.
- **Rules about roles** are in `src/AppTemplate.Domain/Users/UserRules.cs`. Hard: nobody except an administrator grants a role to themselves (`user.no_self_grant`), and only an administrator grants or revokes admin (`user.admin_by_admin`). Soft: at least two administrators (`user.two_admins`), and administrators do not revoke their own admin role (`user.own_admin_role`). Their owner and decisions are examples to replace. They do not apply to the system, so the development sign-in can still set any role.
- **Endpoints**: `GET /api/auth/session`, `GET /api/auth/sign-in?returnUrl=` and `POST /api/auth/sign-out`. The browser gets the cookie `app.session`: 8 hours, renewed by use, holding the user id only. The change stream and requests with the header `X-Background: 1` do not count as use; the web app sends that header when nobody has touched the page for a minute. Agents need no cookie.
- **Adding a provider**: implement `IAuthProvider`, select it in `AuthSetup.AddProvider` by `Auth:Provider`, and register users through `UserProvisioning`. None ships yet.

**Agents.** A user connects their own AI agents, such as Claude Code or Codex, and chooses what each may do. An `AgentConnection` holds the user, a name, a list of permissions and a last day. The agent gets a token and calls as that user.

- **Both must allow a call**: the user's roles *and* the connection's permissions, read from the database on every call. A user who loses a role takes it from their agents at once; one who gains a role gives them nothing until they allow it. `CurrentUser.Can` is the one place that decides.
- **Who may connect agents** has `agents.connect`: `member`, `viewer` and the example's `officer`. A user can allow only permissions they have. When they lose `agents.connect`, their agents stop.
- **`PeopleOnly = true`** on an `[Action]` or `[Query]` keeps it from every agent: it is no MCP tool, and a token gets `auth.people_only`. Use it for an operation that decides what agents may do, or that only a person may answer for. A permission that only such operations use cannot be given to an agent.
- **The token** is `agt_<connection id>_<signature>`, sent as `Authorization: Bearer …`. It is derived from `Agents:SigningKey` and shown once, in the answer to `create_agent_connection`; only the connection is stored. It works on `/mcp`, `/api/actions` and `/api/queries`, and nowhere else: an agent gets no session and no change stream. A wrong token is refused, never ignored, also in Development.
- **It ends** after its last day, at midnight in `Settings:TimeZone`, at most 365 days ahead. There is no way to extend it: connect again.
- **Actions**: `create_agent_connection`, `update_agent_connection` (name and permissions), `disconnect_agent_connection`, `list_agent_connections` and `list_agent_permissions` for one's own agents; `list_all_agent_connections` for administrators, who can also disconnect any of them. All are `PeopleOnly`.
- **In the web app**: `/agents` ("My agents") connects, limits and disconnects one's own; `/admin/agents` lists everyone's. The form offers "None", "Read" and "Read and change" per area, which is the part of a permission before its dot. New permissions appear by themselves; `src/web/src/lib/agent-areas.ts` can give an area a better name.
- **Errors**: `auth.token_invalid` (401; `details.reason` is `unknown`, `ended`, `disconnected` or `not_allowed`), `auth.agent_limited` (403; the user may, this agent may not) and `auth.people_only` (403).
- **Last use** is stored at most every 5 minutes, by `AgentUsageStore`, without an event or a new `Version`.

**The development sign-in** (`Auth:Provider` = `Dev`, set in `appsettings.Development.json`) asks for a name and roles, and no password. A new user is an administrator unless you choose other roles. It exists only in the Development environment; the app refuses to start with it anywhere else.

- Browser: the form at `/dev/sign-in`, which the web app opens by itself through `/api/auth/sign-in`. It keeps the roles a user has unless you untick that. It is a page of the web app (`src/web/src/dev/`) that exists only on Vite's development server; `scripts/verify.sh web` checks that the production bundle does not hold it. An Api that serves a built web app has no form: use the header below.
- curl and scripts: `X-Dev-User: alice`, optionally `X-Dev-Roles: viewer` (comma-separated, sets exactly these roles; empty for none) and `X-Dev-Scope: app.read`. Any other `X-Dev-*` header is refused. Without a header, `/api` answers `auth.required`.
- Several users in one browser: open the web app as `http://alice.localhost:<port>` and `http://bob.localhost:<port>`. Cookies belong to a host name, so each name has its own session. The browser must reach the app through localhost; from another machine, use separate browser profiles.
- MCP: a client that sends no header is the user `dev-agent`, an administrator. Add the same headers to the client's configuration to be someone else, or an agent's token to be that agent. Not both: that is refused.

**Demo data** fills a development database with example records: the command "Add demo data" on the `api` resource in the Aspire dashboard, or `curl -X POST http://localhost:5180/api/dev/demo-data`. It exists only in Development, and a second run adds nothing.

- An `IDemoData` in a feature folder lists the steps in order of time, each an action with its moment and input (`src/AppTemplate.Api/Features/Homes/HousingDemoData.cs`). It is found by itself. A step's key is the reference of its cause (`Cause.Job("demo-data", key)`), which is how a later run knows what was done: never rename a key or use one twice, and add new steps at the end.
- `DemoDataRunner` runs them on a pipeline with a clock of its own. Nothing else can choose the time of a change.
- Event handlers run later, with the real clock. For a moment in the past, the steps do the handler's work themselves, and the handler then changes nothing.
- A step cannot override a soft rule, so plan one that breaks none.
- The people sign in through the development sign-in by name: `helen` (administrator), `priya` and `owen` (officers), `tom`, `jack`, `amina` and `nadia` (tenants), `rob` and `gita` (contractors).

## Business rules

A rule is something a person or an authority outside the code decided, with a source that can be named. Ordinary failures (a missing id, a format, a finished state) stay `AppError`s.

- **Declared once** in the Domain as a `static readonly` field with id, statement, owner, topic, validity and sources. Each source has a type, a weight and what it establishes, so an internal number is never shown as law. `list_rules` is the catalogue; `topic`, `strength`, `sourceType` (binding sources only) and `concernsMe` (rules that guard an action the caller may use) narrow it.
- **A topic** says what a rule or a setting is about, and is only for finding it: it never decides access. Declare it once in `<Aggregate>Topics.cs` (`src/AppTemplate.Domain/Users/UserTopics.cs`), and let the rules and settings of one subject share it.
- **Hard rules block**, and nobody can override them. The aggregate evaluates them in one check method and calls `Enforce` before it changes state, so every caller meets the same rule. The error is always `rule.blocked` (409); `details.rules[]` holds each broken rule with its sources, and `details.retryAfter` when it stops applying, if known.
- **Soft rules warn**, and a caller can override them. The preview's warning carries the `rule`; execute then needs its id in `acknowledgedRules` plus a `reason`, or it fails with `rule.acknowledgement_required` (409, the same token still works). An agent asks the user first. In-process code can never override: `ActionRunner` returns the error with `RetryAfter`, and the caller waits or leaves it to a person. Each override is stored in `RuleOverrides` with the change, and `get_history` shows it as `overriddenRules`.
- **Listed by the action** through `IGuardedByRules.Rules`, which feeds the tool description and the catalogue. Enforcing a rule the action does not list fails as `internal.unexpected`.
- **What applies now** is answered by `check_rules` (`aggregateType`, `aggregateId`): each rule of each guarded action as `broken`, `ok`, `not_in_force` or `depends_on_input`. The action implements `ICheckRulesNow<TSubject>`, which calls the same aggregate check. It covers business rules only, so it never says that an action is allowed; preview stays the authority.
- **Shown** in the web app's `/rules` page, from `list_rules`. The `rule.id` span tag finds the calls a rule stopped.
- The token binds the broken rules. A rule that starts to block between preview and execute gives `preview.stale` with `details.cause.code` = `rule.blocked`; one that starts to warn gives reason `changes_differ`. The save also checks the `Version` of each aggregate a rule was checked on, changed or not, so a write to it after the check gives reason `concurrent_write`.

## Settings

A setting is a named business value that people and agents change while the app runs, such as a limit or a number of days. It is declared once in code; its values are stored, dated and changed only through actions. Recipe: `skill:add-setting`.

| Kind of value | Who decides | Changes | Lives in |
|---|---|---|---|
| Business setting | A business owner | While running, through an action, with history | A setting |
| Number set by law or contract | An authority | Deploy | Code: a `HardRule`, and the end of a setting's range |
| Technical configuration | The operator | Deploy or restart | `appsettings`, options classes |
| Secret | The operator | Rotation | Environment or secret store; never a setting |
| Feature flag | The team | Temporary, chooses a code path | A flag library; not settings |

- **Declared** as a `static readonly Setting<T>` in `<Aggregate>Settings.cs` (`src/AppTemplate.Domain/WorkOrders/WorkOrderSettings.cs`): name, label, description, unit, owner, topic (see "Business rules"), default, range, levels and who may change it. `T` is `int`, `decimal`, `TimeSpan` or `TimeOnly`. **Never rename a setting**; change its `Label` instead. A new type needs a new name.
- **The range** is code. Each end has a reason, or the `HardRule` that sets it, so a setting can be stricter than a rule and never looser. A stored value outside a narrowed range counts as the nearest end and is marked `clamped`. A hard rule that sets an end is declared in the same `<Aggregate>Settings.cs`, above the setting: in `<Aggregate>Rules.cs` it would make a static initialisation cycle with the rule that reads the setting.
- **Levels.** `standard` always exists. A setting may add one more specific level, such as `building`; that level's value for one scope wins over the standard one. A level's scopes are an `ISettingLevelScope` in the feature folder, found by itself, which answers whether a scope exists and the caller may see it (`IsVisible`), and whether they may change its value (`MayChange`; `BuildingSettingLevel`).
- **Start dates.** A change starts now, or at midnight of a later day (`startsOn`) in `Settings:TimeZone` (an IANA id, default `UTC`; set it once). Never in the past. Earlier values are kept, so "what applied on 3 March?" always has one answer. A planned change can be withdrawn before it starts.
- **The default is stored.** At startup each declared setting without a stored value gets its `Default` as its first standard value, through `seed_setting`, and `/health` waits for it. After that the stored value is the truth: editing `Default` changes nothing in a database that has the setting, and startup logs a warning when they differ.
- **Reading.** An action reads a value with `ctx.Settings.Get(setting, scope)`, and passes it into the domain as a `SettingValue<T>`. A rule that reads one names it in its `Settings` and its statement (`{work_order.cost_limit}`), and `list_rules`, `check_rules` and the warnings show the value in force.
- **Who may change what.** Each setting names two permissions: `ChangePermission` for its standard value and `ScopeChangePermission` for the value of one scope. Both default to `settings.manage`, which only administrators have. For a scope, the level's `MayChange` must agree too: seeing a scope does not mean being allowed to change it. The errors are `auth.forbidden`, which names the missing permission, and `auth.record_forbidden`. The three actions themselves need `settings.change`, which alone changes nothing, so a role that gets a setting's permission needs both. Reading is not limited per setting: `settings.read` shows all of them.
- **Actions**: `change_setting`, `reset_setting` (a specific level follows the standard again) and `withdraw_setting_change` with `settings.change`; `list_settings` and `get_setting` with `settings.read`. `list_settings` filters by `topic` and `canChange`, and each setting's `canChange` says whether the caller may change its `standard` value and that of the `scope` asked about. The web app shows a change by it, never by a permission. An `ISettingImpact` in the feature folder adds a sentence to a change's preview summary, such as how many records exceed a lower limit.
- **No event when a value comes into force.** A planned value starts by the clock alone, so nothing tells open pages. They show it at their next refetch or reload; the rules page reads its rules again each time it is shown.
- **Access.** Setting records are not access-grouped. Every setting action and query checks a scope with `ISettingLevelScope.IsVisible`, and answers `setting.scope_not_found` for a hidden scope too. Known limit: history does not check the scope. A user with `settings.read` and `history.read` sees each specific-level record's changes, values and scope id in `list_activity`, without knowing its id, reads them with `get_history`, and gets its change hints. `get_history` also shows, as `settingsUsed`, the value, scope id and entry id of each setting a change of a visible record read. This exposes nothing while every scope is visible to everyone with `settings.read`, as in the example. Before adding a level whose scopes some users may not see, decide how history hides them: those three readers hide records only by access groups, and `settingsUsed` not at all.

## History

Every committed execute stores each domain event it raised as an append-only row in the `History` table, in the same transaction as the aggregate change. A row holds the event's `[Event]` name and version, the payload, the aggregate type, id and version, the action, the channel (`http`, `mcp` or `in_process`), the MCP client when known, the user who did it, the caller's `reason` and the `traceId`. `get_history` returns the user as `userId` and `userName` (the name they have now); both are null when the system made the change. When a connected agent made it for that user, `agentConnectionId` and `agentName` say which one, also after it was disconnected.

- Read it with the `get_history` query (`aggregateType`, `aggregateId`, optional `limit`), oldest first paged with `afterId`, or `newestFirst: true` paged back with `beforeId`.
- `list_activity` answers what happened lately over all records: newest first, filtered by `aggregateType`, `madeBy` (`person`, `agent` or `system`; everything over MCP or with an agent's token is `agent`) and `userName`, paged back with `beforeId` = the last `change.id`. The web app's `/activity` page reads it. A type names its records there by implementing `IRecordNames` in its feature folder, as `src/AppTemplate.Api/Features/Buildings/BuildingRecordNames.cs` does; it is found by itself. Without one, the entries have no `recordName`. A name reaches everyone who may read the history, so it must not hold a secret.
- Event names are the history contract: never rename one; bump its version when the payload changes. `EventNameTests` checks they are unique and well formed. Drain the outbox before deploying a version bump: a pending handler delivery of the old version is marked dead, never decoded best-effort.
- A preview, a stale execute and a failed execute write nothing.

**Why each change happened.** Every row also stores its cause, so a record that handlers, jobs, people and agents change over months still says why. Grounds of a decision (which limit, how long it waited) are not causes: put them in the event's payload (`skill:domain-modeling`).

- **The cause** is `cause.kind`: `request` (a person or agent over HTTP or MCP), `event` (a handler answered an earlier change), `schedule` (a planned run was due, with its date in `cause.dueAt`), `job` or `external` (a message from outside). `cause.basis` is `recorded` when the framework saw it and `stated` when app code declared it. `reason` is what the caller claimed. HTTP and MCP callers cannot claim a cause; they give a `reason`.
- **The chain.** `causationId` is the history row that led to the change; `correlationId` is the chain, the `ExecutionId` of the execute that started it. `get_history` adds `causedBy` (the parent row), `setOffBy` (whose change started the chain, and by which agent, for a change by the system; not who approved it), `chainChanges` (how many executes the chain holds, hidden ones included) and `chainUnfinished` (how many of its runs are still open and of its handlers have not finished or gave up; the web app offers the chain when there is another change or such a step), `step` and `settingsUsed` (the setting values the action read, shown only to `settings.read`). A row of a record the reader may not see appears as `hidden` with ids and time only. Rows from before causes were recorded have none.
- **A whole chain** is `get_history_chain` (`correlationId`, `afterId`, `limit`): its changes across records, oldest first, one per execute with all its entries. `causedBy` there is the parent's `executionId`. `status.state` says whether it is over: `needs_attention`, `working`, `waiting`, `paused` or `finished`, the first that applies. The `steps` of a change are what it set off that made no change, or not yet: a handler that has not finished (`working`, `retrying`, `gave_up`) and a run (`planned`, `paused`, `needs_attention`, `called_off`, `moved`, `done`), with `endedBy` naming the change that called it off or moved it to another chain. A step is as visible as its change, but the state counts hidden ones too. A step's `why` and a run's `error` need `schedule.read`, a handler's `error` needs `outbox.read`. A handler that gave up keeps its chain at `needs_attention`, because nothing runs it again. In the web app it is `<ChainTree>` (`src/web/src/components/chain-tree.tsx`).
- **`ActionRunner` needs a cause** outside an event handler: `runner.RunAsync(name, input, reason, ct, cause: Cause.Job("nightly-close", runId))` or `Cause.External("mail-import", messageId)`. Names match `^[a-z0-9-]+$`; a reference is cut to 200 characters and must hold no personal data. A handler passes none: the outbox sets the cause to the event it delivers, also for a handler that opens its own scope. A missing cause outside a handler, or one given inside it, throws. A process step is optional: `step: new ProcessStep("ticket-escalation", 1, "remind")`.
- **Settings used** are stored in `SettingUses` with the change: each value the action read through `ctx.Settings`, its level, scope and entry.

## Live updates

An open page follows changes by other users and agents within about a second. Every committed change is in `History`, and every open page refetches the queries that a hint affects (see "Client cache"). The code is in `src/AppTemplate.Api/Actions/LiveUpdates/`.

- **The feed.** Each instance polls `History` (`ChangeFeedPoller`) and passes the rows to its own streams (`ChangeHub`). Never use an outbox subscriber to reach browsers: the outbox gives each event to one instance, and the streams are spread over all of them.
- **The stream** is `GET /api/changes` (server-sent events), with optional `types=Building,User`. It needs the `app.read` scope. Events: `hello` (user id), `changes` (`type`, `id` and `version` of each changed aggregate), `reset` and `ping`.
- **Hints carry no data**, only what changed. The browser runs its queries again, and access is checked there. A hint reaches only users who may see the record, by the type's `[ReadPermission]` and the record's access groups; after a move or unshare, also the users of the groups it left.
- **Reconnecting.** Every event carries a position as its SSE id. A browser that comes back with one (`Last-Event-ID` or `after`) gets what it missed. It gets `reset` with `clear: true` instead when it missed too much, when the position is unknown or when its access changed meanwhile. A role or membership change also resets an open stream.
- **Late commits.** Postgres assigns ids before commit, so a lower id can appear after a higher one. The position therefore trails the newest row by `LateCommitWindow`, and a resumed stream may repeat hints. A transaction that takes longer than the window to commit is missed until the next change or reload.
- **After a start**, an instance cannot know what the streams that are already open have missed, so its first poll sends them `reset` with `clear: false`.
- **Settings**, section `LiveUpdates`: `WorkerEnabled` (true), `PollInterval` (500 ms), `LateCommitWindow` (5 s), `MaxReplayRows` (5000), `MaxStreamLifetime` (15 min, varied by 20 percent; the browser then reconnects and is checked again), `HeartbeatInterval` (20 s).
- **Meters** on `AppTemplate.Actions`: `live_updates.streams`, `live_updates.hints`, `live_updates.replays`, `live_updates.resets` (by `reason`) and `live_updates.lag`.
- **Tests.** The worker is off in tests. Call `ChangeFeedPoller.PollOnceAsync` once before opening a stream, and again after the change. Never turn the worker on in the fast suite: all contexts there share one SQLite connection, which is not safe to use from two threads.

## Client cache

The browser keeps what it has read, and reads ahead, so that a page opens at once. The cache is TanStack Query's, in memory. What the user opened is also stored in the browser, encrypted, for the next visit.

- **Definitions.** Every cached query is defined once, in `src/web/src/api/queries.ts` or a `<aggregate>-queries.ts` beside it, with `definePagedList`, `defineList` or `defineRecord`. Pages, live updates and prefetching all use that definition. Never write a `queryKey` in a page.
- **A query over every type**, such as `list_activity`, says `showsAll` instead, and any change refetches it.
- **Name every type it shows.** A hint refetches the lists of its type and the record it names. A query that also shows data of another type, such as the name of a user, must list that type in `alsoShows`, **or it shows old data** until something else refetches it.
- **What refetches.** An affected query on screen refetches at once. One that is not on screen becomes stale and refetches when it is opened. The 20 records and 5 lists opened last also refetch in the background.
- **Own changes.** The execute response names what the action changed in `aggregates` (`type`, `id`, `version`), so the dialogs refetch without waiting for the change stream, and its echo is skipped.
- **Freshness.** While the page follows the change stream, data counts as fresh for 10 minutes, and what is still on screen then is read again in case a hint was missed; without the stream it is stale at once, as before. Data of no aggregate, such as `list_rules`, is never fresh. Neither is a list defined with `neverFresh`, for something that changes without a hint, such as an agent's last use. A chain on screen is read again every 2 to 60 seconds while one of its handlers works or one of its runs is due, because a handler or a run that finishes without a change raises no event.
- **Prefetching.** Lists load ahead the record under the mouse or focus, every record of a list with at most 5 rows, and the next page. A page's `prefetch` can add more. The menu's lists (`preload` in `src/web/src/lib/nav.ts`) load once the first page has its data. Only pointing at a row skips the limits: 2 requests at a time, and none while nobody is at the page.
- **Access.** A refused refetch removes the data from the screen and the cache, and a `reset` with `clear: true` drops everything not on screen. Both also delete it from the store below.
- **The next visit.** Lists, searches and records that the user opened are stored for 7 days after the last view, encrypted, and show at once on the next visit. The page says "Updating…" until the server has answered. The rules and the Activity list are stored too; previews, history panels and what was only loaded ahead are not. A definition with `stored: false` keeps its data off the computer. After sign-in, the 20 records and 5 lists viewed last are loaded and refreshed in the background.
- **Code that shapes stored data lives in `src/web/src/api/`.** The build hashes that folder and `openapi.json`, and data stored by a build with another hash is not found. Shaped elsewhere, an old answer could break a new page. Define queries at module level: a stored page is refreshed through its definition.
- **The store** (`src/web/src/lib/stored-pages.ts`, `page-store.ts`, `entry-db.ts`, `cache-crypto.ts`) never delays a request, and every failure of it only means that nothing is stored. Its key comes with the session, see "Security".
- **Numbers** are in `src/web/src/lib/cache-config.ts`, and only there.

## Outbox and side effects

Side effects of a committed action (in-process handlers, external publishers, webhooks) are delivered through a transactional outbox. Every execute writes one `OutboxDeliveries` row per raised event and subscriber, in the same save as the aggregate and its history; `OutboxWorker` then claims rows (`FOR UPDATE SKIP LOCKED` on Postgres, in `src/AppTemplate.Api/Data/OutboxStore.cs`) and delivers them.

- **Subscribers.** A handler implements `IDomainEventHandler<TEvent>` and registers with `services.AddEventHandler<THandler>()`; a publisher implements `IEventPublisher` (receives an `OutboxEnvelope`) and registers with `services.AddEventPublisher<TPublisher>()`. Both need `[Subscriber("stable-name")]` (`^[a-z0-9-]+$`, unique): the name is the row's key (`handler:<name>`, `publisher:<name>`), so never rename it while rows are pending. A publisher's `[Subscriber(..., Events = [typeof(BuildingRenamed)])]` limits the events it gets.
- **Webhooks.** Runtime agents manage them with `create_webhook_subscription` (`url`, `events`), `delete_webhook_subscription` and `list_webhook_subscriptions` (`list_webhook_events` names the events); the row's key is `webhook:<subscription id>`. Each event is a `POST` of the same envelope publishers get, signed per Standard Webhooks v1: `Webhook-Id` (the delivery id; receivers dedupe on it), `Webhook-Timestamp` (unix seconds) and `Webhook-Signature` (`v1,` + base64 HMAC-SHA256 of `{id}.{timestamp}.{body}`). The `whsec_` secret is returned once, by the create execute, and never stored: it is derived from `Webhooks:SigningKey` and the id. 2xx is success; anything else, a redirect or 10 s without an answer fails the attempt. A deleted subscription, a host no longer allowed, or an event no longer marked `IWebhookEvent` makes its rows dead at once. Only events whose record implements `IWebhookEvent` are offered or sent, also with `*`: the payload leaves the app, so mark an event only when every receiver may see all of it. `webhook_subscription.*` events are not marked: their payloads hold other receivers' URLs.
- **Preview.** Each preview `sideEffects` entry lists `event` (class name), `eventType` (the `[Event]` name), `payload` and `subscribers` (the keys registered for it). The token does not bind `subscribers`: execute delivers to whoever is subscribed at commit.
- **At least once.** Make every subscriber idempotent. A handler can inject `OutboxDeliveryContext` (`DeliveryId`, `Attempt`); publishers dedupe on `envelope.Id`. A handler that changes state calls an action through `ActionRunner`, without a cause: its change is linked to the event it handles.
- **Chain ids.** The envelope also holds `eventId` (the event's history row), `correlationId` and `causationId`, so a receiver can link what it does back to the change. It never holds the cause's kind, name, reference, step or user.
- **Ordering.** Per subscriber and aggregate: a later event waits until the earlier one is done or dead. Other aggregates and subscribers keep flowing.
- **Lanes.** Webhooks have their own worker loop, which delivers up to `Outbox:WebhookConcurrency` (20) at once; handlers and publishers share the other, one delivery at a time. A hanging receiver never delays a handler. It can delay other webhooks by up to one 10 s timeout per claimed batch, and a long backlog for it takes slots from them.
- **Failures.** A throw or a timeout (`Outbox:HandlerTimeout`, 30 s) retries after 10 s, doubling up to 1 h; after 10 attempts the row is `dead`, which unblocks the aggregate's later rows. An unknown subscriber, a deleted webhook, an unknown event version or an unreadable payload is dead at once. Dead rows are kept; done rows are deleted after 7 days. Settings live in the `Outbox` section (`OutboxOptions`).
- **Seeing it.** `list_outbox_deliveries` (filters: `status`, `subscriber`, `aggregateType`, `aggregateId`; newest first, `beforeId` paging) shows dead or stuck rows. Each attempt is a span `outbox deliver {subscriber}` linked to the execute's trace.
- **Tests.** The worker is off in tests (`Outbox:WorkerEnabled=false`). Call `await DrainOutboxAsync()` before asserting on a side effect, and advance `Factory.Time` to reach a retry.
- **State changes.** Besides `ActionPipeline`, `StateChangeTests` lets only `OutboxStore`, `ScheduledRunStore` and `AgentUsageStore` change rows: deliveries, the claims of planned runs and the last use of an agent are bookkeeping, not business state. The last use is a shadow property, and a preview shows no shadow property except a foreign key.

## Scheduled runs

An action can plan another action for a later time: a reminder, an expiry, a closing when nobody answers. The run is saved together with the change that plans it, waits in the database for days or years, and takes effect at most once, also with several instances and after a crash. Only actions plan runs; there is no tool that schedules any action. The code is in `src/AppTemplate.Api/Actions/Scheduling/`, `src/AppTemplate.Api/Data/ScheduledRunStore.cs` and `src/AppTemplate.Api/Features/Scheduling/`; `src/AppTemplate.Api/Features/Repairs/RepairSchedule.cs` is the example.

- **Plan** in `Apply`, after the domain method succeeded: `await ctx.Schedule(subject, input, new() { Purpose, Due, Why, Group, OnPause })`. The subject is the tracked aggregate root that the run is about; the input is that of the planned action, which carries `[Schedulable(1)]`. `await ctx.CancelRuns(subject, purpose)` takes it back when the reason is gone; it never cancels the run that is executing.
- **One open run per record and purpose.** Planning the same purpose again moves the run, so plan only when the reason is new: a repeated call would move the date. Never rename a purpose or a group while runs are open.
- **The date** must not make the preview stale. `Due.At(moment, rule)` is for a moment that a second call would give too, such as the end of a day. `Due.After(period)`, and `Due.WhenSaved(moment, rule)` for a moment calculated from the clock, show "when saved". `Due.Local(day, time, zone?)` is a time on the wall clock.
- **What the preview shows.** Everyone who may call the planning action sees `Why` and the rule, also without `schedule.read`. The input is always withheld.
- **A run belongs to its subject**, which raises its events (`schedule.run_planned`, `schedule.run_cancelled` and so on) and gets a new `Version`. History, live updates and access groups therefore treat it like any other change of the record. Deleting the record cancels its open runs.
- **Running.** `SchedulerWorker` claims due runs and executes them through `ActionRunner` as the system: no permission or access group is checked then, but validation, rules and domain checks are. The run is marked done in the same save as its effect. The cause is `schedule`, with the purpose, the run id, the date, and the planning change as `causationId`; `Why` becomes the `reason`. The action must check itself whether it is too late to be useful.
- **When a run does not succeed.** An exception, a timeout or a concurrent write is tried again with growing waits, 10 times. A business rule that says when it stops applying is waited for, at most 30 days. Anything else, such as a rule without an end or a domain error, sets `NeedsAttention`: `list_scheduled_runs` shows it with `lastErrorCode`, and a person retries, moves or cancels it. The system never overrides a soft rule.
- **Groups** limit how many runs start in an hour, and optionally in a day, over all instances. That also spreads what is overdue after a stop. A group is a `static readonly ScheduleGroup` in `<Aggregate>Schedules.cs`; its limits are settings with a smallest value of 1.
- **Pause one record**: `pause_schedule` holds everything planned for it, also what is planned meanwhile, and `resume_schedule` ends that. Each run's `OnPause`, which has no default, says what happens to its date. `MoveDate`: it gets the waiting time that was left, counted from the resume, and at the same time of day when it was planned with `Due.Local`. `KeepDate`: the date stays, and the run starts soon when it has passed. A run that needs attention is not paused. `get_schedule_status` says whether a record is paused.
- **Emergency stop**: `stop_schedule_group` stops new starts of a group on every instance. A run that is executing finishes, and no date changes. After `release_schedule_group` the overdue runs start within the group's limit; its preview says how many wait. `list_schedule_groups` shows each group's limits, stop and counts.
- **Holidays and nights.** An app that calculates a date itself skips them there. For a date that a pause moves, register one `IDueDateAdjuster` singleton: it gets the new date and returns the same or a later one.
- **Deploys.** The stored input has the version in `[Schedulable(version)]`. A changed input needs a higher version and a step in `UpgradeInput`; a renamed action keeps its old name in `FormerNames`. `SchedulableInputTests` compares each input with its snapshot in `tests/AppTemplate.Architecture.Tests/ScheduledInputs/`. At startup the app logs an error for open runs it cannot run, and such a run gets `NeedsAttention` with `schedule.cannot_run` when it is due. Known limit: while old and new instances run side by side, an old one can flag a due run of the new version so; `retry_scheduled_run` fixes it.
- **Actions**: `list_scheduled_runs`, `get_schedule_status` and `list_schedule_groups` with `schedule.read`; `cancel_scheduled_run`, `move_scheduled_run`, `retry_scheduled_run`, `pause_schedule` and `resume_schedule` with `schedule.manage`; `stop_schedule_group` and `release_schedule_group` with `schedule.control`, which only administrators have. Changing a run, or pausing a record, also needs the subject type's `[ReadPermission]` and access to the record. When not everyone who may see a record may change it, an `IManagesSchedule` in the feature folder says whose runs the caller may change; it is found by itself.
- **In the web app**: the `/schedule` page lists the runs of every record and holds the groups with their stop. A record's own page shows what is planned for it, with pause and resume, through `<PlannedRuns>` (`src/web/src/components/planned-runs.tsx`). A type that has runs needs its line in `src/web/src/lib/records.ts`. An action and a purpose read as words made from their names; `src/web/src/lib/change-labels.ts` can give an action better ones.
- **A changed setting does not move runs already planned.** An app that wants that plans again, from a handler of `setting.value_scheduled`.
- **Configuration**, section `Scheduler`: `WorkerEnabled` (true), `PollInterval` (1 s), `BatchSize` (10), `LeaseDuration` (60 s), `RunTimeout` (30 s), `MaxFailures` (10), `RuleWaitLimit` (30 days) and `RetentionDays` (90, after which done and cancelled runs are deleted; history keeps their events).
- **Seeing it.** Each attempt is a span `schedule run {purpose}`, linked to the trace that planned it. Meters: `scheduler.runs` (by group and outcome), `scheduler.lateness`, `scheduler.overdue` and `scheduler.needs_attention`.
- **Tests.** The worker is off in tests. Advance `Factory.Time` and call `await RunScheduledAsync()`. Test an action that plans with `PreviewAndExecuteLater`, which moves the clock between preview and execute: with a clock that stands still, a wrong `Due.At` is not found.

## Errors

Every error is RFC 9457 ProblemDetails (`application/problem+json`), the same JSON on HTTP and on MCP (`isError: true`): `type`, `title`, `status`, `detail`, `instance`, plus `code`, `details`, `suggestion` and `traceId`. Every response carries an `X-Trace-Id` header.

- Define errors as `sealed record`s deriving from `AppError` with `[Error("area.snake_case", ErrorKind.X, "Stable title")]`. See `src/AppTemplate.Domain/Buildings/BuildingErrors.cs`.
- Codes match `^[a-z_]+\.[a-z_]+$` and are unique. Status comes from `ErrorKind`: Validation 422, NotFound 404, Conflict 409, Precondition 409, BadRequest 400, Unauthenticated 401, Forbidden 403, Unexpected 500.
- `validation.failed` lists `details.fields[]` with `{ field, code, message, suggestion }`. Field codes come from the VO error (`building_name.too_long`) or `.WithErrorCode`.
- A good `suggestion` is the next step an agent can take, and names a tool when one helps: "Choose a different name; search list_buildings for the name to see which exist." It never just restates the error.
- Framework codes: `auth.required`, `auth.forbidden`, `auth.insufficient_scope`, `auth.record_forbidden`, `auth.token_invalid`, `auth.agent_limited`, `auth.people_only`, `request.malformed`, `request.not_found`, `request.forbidden_origin`, `internal.unexpected`, `preview.token_invalid`, `preview.token_mismatch`, `preview.expired`, `preview.stale`, `preview.already_executed`, `rule.acknowledgement_required`.
- Setting codes: `setting.not_found`, `setting.record_not_found`, `setting.level_not_allowed`, `setting.scope_not_found`, `setting.out_of_range` (`details` hold `min` and `max`, each with the rule that sets it), `setting.starts_in_past`, `setting.entry_not_found`, `setting.entry_started`. Preview warnings: `setting.unchanged` and `setting.change_planned`.

## Security

- **Origin check (DNS-rebinding protection).** `OriginCheckMiddleware` (`src/AppTemplate.Api/Actions/Http/OriginCheckMiddleware.cs`) guards `/api` and `/mcp`. A request with an `Origin` header passes only from a loopback origin (`http(s)://localhost`, `127.0.0.1` or `[::1]`, any port) or an origin listed in `Security:AllowedOrigins`. Anything else gets `403 request.forbidden_origin`. Requests without `Origin` (agents, MCP clients, curl) pass. The Vite dev proxy forwards the browser's localhost `Origin`, so the dev UI passes.
- **Production.** Add the app's public origin, for example `https://app.example.com`, to `Security:AllowedOrigins` (env `Security__AllowedOrigins__0`), or the deployed UI gets 403. Set `AllowedHosts` to the real host names. Development already restricts it to `localhost;127.0.0.1` in `appsettings.Development.json`.
- **Webhooks** are off until `Webhooks:AllowedHosts` (env `Webhooks__AllowedHosts__0`) lists a host; `Webhooks:SigningKey` (at least 32 bytes) is then required, and the AppHost generates it. Anyone with `webhooks.manage` (by default only `admin`) can send every event's data to any listed host, so list only hosts you control. Entries are exact host names on any port, without wildcards; http works only for loopback hosts, which must be listed too. A host name resolves through DNS at delivery, so the allowlist trusts its DNS. The web app's `/admin/webhooks` page manages them. Changing `Webhooks:SigningKey` changes every subscription's secret.
- **Sign-in.** The only provider so far is the development sign-in, so the app does not start outside Development until you add a real one (see "Auth"). Anyone who can reach a development instance is an administrator: keep it on localhost.
- **Agent tokens** are off until `Agents:SigningKey` (env `Agents__SigningKey`, at least 32 bytes; the AppHost generates it) is set. Whoever has the key can act as any connected agent. Changing it stops every connection, which is the answer to a leak. Never log a token or put one in an error, a query cache or a URL. An agent's token is as good as its user within its limits, so production needs TLS.
- **Several instances** need the same `Preview:SigningKey` and `Agents:SigningKey`, or one refuses a token the other issued, and shared Data Protection keys (below).
- **What the browser stores** (see "Client cache") is encrypted with a key that the Api derives from `ClientCache:MasterKey` (env `ClientCache__MasterKey`, at least 32 bytes; the AppHost generates it), the user, their permissions and their access groups. Without the setting nothing is stored. Every instance needs the same one, and changing it makes every browser start empty. The key is only in the answer to `GET /api/auth/session` and in memory: never log that answer.
  - It protects against someone who has the disk but no valid session, another user of the same browser, and a user who lost access. It does not protect against malicious script in a signed-in page. How many entries there are, their size and when they were viewed is readable.
  - Every answer of an action or query names its user in the header `X-User-Id`. When someone else signed in in another tab, the page drops the answer and loads again, so nothing of theirs is shown or stored as the first user's.
  - Signing out keeps the entries. After a change of access they can no longer be read, and are deleted at once or, when nobody was at the page, after 7 days.
  - The browser encrypts only over HTTPS or on localhost. Anywhere else nothing is stored.
- **The change stream** holds a connection per tab. Browsers open at most 6 HTTP/1.1 connections per host, so production needs HTTP/2, which needs TLS. A proxy in front must not buffer `/api/changes` and must allow a response that stays open for 20 minutes.
- **`*.localhost` origins** pass the origin check in Development only. The name is reserved for the local machine.
- **Start production with an empty database.** Users that the development sign-in created are ordinary rows, some of them administrators.
- **The session cookie** is encrypted with ASP.NET Core Data Protection keys. Persist and share them when the app runs in a container or as several instances; otherwise a restart signs everyone out and instances refuse each other's cookies.

## Commands

| Task | Command |
|---|---|
| Is it green? The final check | `scripts/verify.sh` (must print `VERIFY OK`; for Markdown-only changes see "Which verify to run") |
| Quick feedback while you work | `scripts/verify.sh <stage>` (see "Which verify to run") |
| Run everything (dashboard, Postgres `appdb` on Podman, `api`, Vite `web`) | `dotnet run --project src/AppTemplate.AppHost` |
| Add demo data to the running app | "Add demo data" on `api` in the Aspire dashboard, or `curl -X POST http://localhost:5180/api/dev/demo-data` |
| Full test suite (the Postgres project needs `DOCKER_HOST`, see "Databases") | `dotnet test --solution AppTemplate.slnx` |
| Postgres tests only | `DOCKER_HOST=unix://$XDG_RUNTIME_DIR/podman/podman.sock dotnet test --project tests/AppTemplate.Api.PostgresTests` |
| Focused tests | `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~RenameBuildingTests"` |
| Web unit tests (Vitest) | `cd src/web && npm run test` |
| Web browser tests (Playwright, mocked Api) | `cd src/web && npm run test:e2e` |
| Add a migration, for both Postgres and SQLite | `scripts/add-migration.sh <Name>` |
| After changing an action's contract | `scripts/update-openapi.sh`, then `cd src/web && npm run gen:api` |
| Rename the template | `scripts/rename.sh <NewName>` (see `skill:rename-template`) |
| Delete the housing example | `scripts/remove-example.sh` (see `skill:remove-example`). CI runs it on every pull request, so a file or line that belongs to the example must be in its list or have a marker |

- `scripts/verify.sh` runs `dotnet build` (warnings are errors), `dotnet test`, the OpenAPI → TypeScript client drift check, then `npm run typecheck`, `npm run lint`, `npm run test`, `npm run build` and `npm run test:e2e` in `src/web`. After the build, the `api`, `db` and `web` stages run at the same time and print their output when they finish; `e2e` runs last. CI (`.github/workflows/ci.yml`) runs each stage as its own step, .NET and web in separate jobs, and in a third job removes the example and checks what is left; the required check `verify` passes only when all of them did. Add a new check to a stage in the script, and a new stage to both files. On GitHub Actions the run's summary page shows each test project's results and, when all tests pass, the merged C# coverage; the full HTML report is the `coverage-report` artifact. Coverage has no minimum: use it to find untested code.
- Tests run on Microsoft.Testing.Platform with xUnit v3. Exit code 8 means zero tests matched: treat it as a failure, not a pass. Check `$?`.
- `dotnet run` uses the AppHost's first launch profile, `http`, which sets `ASPIRE_ALLOW_UNSECURED_TRANSPORT=true`. The dashboard is on `http://localhost:15165`; the console prints its login link. The Api is on `http://localhost:5180`, with MCP at `http://localhost:5180/mcp`, OpenAPI at `/openapi/v1.json` and health at `/health`.
- If NuGet restore hangs, set `DOTNET_SYSTEM_NET_DISABLEIPV6=1`. The repo scripts already default it.

### Which verify to run

| Command | Use it while working on |
|---|---|
| `scripts/verify.sh build` | Any C# change, as a quick check |
| `scripts/verify.sh api` | Actions, domain, auth, live updates on the server, `AGENTS.md`, skills |
| `scripts/verify.sh db` | Migrations, EF mappings, locking, outbox or change feed storage |
| `scripts/verify.sh web` | Anything in `src/web`, including the live-update client in `src/web/src/lib/` |
| `scripts/verify.sh e2e` | Pages, components, navigation, theme, live updates in the browser |
| `scripts/verify.sh` | **Always, as the final check**, unless only Markdown changed (see below) |

A change to an action's input, output or error codes needs `api` and `web`. Stages are for quick feedback only and end with `STAGE OK`. After the last change, and before you claim that work is done or open a pull request, `scripts/verify.sh` without arguments must print `VERIFY OK`. Run it once, at the end; run it again only after a further change or a failure. While you work, run only the tests for what you changed. A stage, or a run with `VERIFY_POSTGRES=0`, never replaces it, with one exception:

**Only Markdown changed.** When every file changed on the branch since the last `VERIFY OK` is a `.md` file (docs, this file, rules, skills), `scripts/verify.sh api` with `STAGE OK` is the final check: it includes the skill lint. Ignore its reminder to run the full verify. Any other file, also a script or JSON file inside a skill, needs the full verify.

## Observability and debugging

Debug in this order (`skill:investigate`): error `code` → `traceId` → trace and logs in the Aspire dashboard or the `aspire` MCP server → the failing test's output. When an aggregate is in an unexpected state, start with `get_history`: it is the durable record, and each row's `traceId` leads to the trace while it is retained.

- Every action phase is a span named `action {name} {phase}` (phase `preview`, `execute` or `query`) on the `AppTemplate.Actions` ActivitySource. Tags: `action.name`, `action.phase`, `action.outcome` (`success` or the error code), `aggregate.type`, `aggregate.id`, `preview.stale_reason`, `rule.id` (the business rules that stopped the call), `user.id` (the caller, when signed in). The `AppTemplate.Actions` Meter counts calls and durations.
- Integration tests write each request's spans and response body to the test output, shown when a test fails.
- The app's own MCP server (`app` in `.mcp.json`) lets you try a feature as a runtime agent would, once the AppHost is running.

## Frontend rules

- Add components with `npx shadcn@latest add <component>`, run from `src/web`. Never edit `src/web/src/components/ui/*`; compose on top.
- Tailwind tokens only. No custom CSS.
- Motion takes 100 to 200 ms, ease-out, and changes only opacity and transform. `<QueryView>` fades content in after a skeleton, and both list components highlight a row that changed while the page is open and say who changed it (`changesOf` tells a `<ListView>` whose history to read), so a page adds neither. One rule in `src/web/src/index.css` switches movement off for reduced motion.
- Wrap each page's route in `<RequirePermission>` (`src/web/src/components/require-permission.tsx`), and show a mutation's button only when `useCan()` (`src/web/src/lib/session-context.ts`) allows it. A change of a setting follows the setting's `canChange` instead. This only hides what would fail; the Api decides.
- A top-level page gets a line in `navItems` (`src/web/src/lib/nav.ts`), with the same permission as its route. The sidebar and the breadcrumbs read it.
- Every page starts with `<PageHeader>` (`src/web/src/components/page-header.tsx`), its only `<h1>`. The "not found", "no access" and "no answer" states of a record page have none: `<EmptyState level={1}>` holds the `<h1>` there. A status is a `<StatusBadge>` (`src/web/src/components/status-badge.tsx`), which never relies on colour alone.
- Every page gets a browser test in `src/web/e2e/`. The Api is mocked there: `api.onQuery('list_x', rows)` and `api.onAction('x')` from `src/web/e2e/fixtures.ts`, and a request without a mock fails the test. Check the page with `expectAccessible(page)` in the light and the dark theme.
- **What a user may not do is left out; what the record does not allow now is shown with the reason.** A menu item takes `blocked: 'This building is archived.'`, and `action` plus the menu's `subject` add what a hard business rule blocks, from `check_rules`. A button in a row is left out instead, and the page says why once.
- A query's states render through `<QueryView>` (`src/web/src/components/query-view.tsx`): skeleton, not found, no access, no answer, problem, and the data with `<LoadError>` above it when a refetch fails.
- A list of a paged query, one that answers with `Page<…>`, uses `<PagedListView>` (`src/web/src/components/paged-list-view.tsx`), which runs the query and lets the server search, filter, sort and page. A list that loads in full uses `<ListView>` (`src/web/src/components/list-view.tsx`), which does that over its rows. Never give one page of rows to `<ListView>`: it would search that page only. Both keep the search, filters and sort in the URL, a paged list also its page, and hidden columns in the browser, and show an `<EmptyState>` for an empty list or a filter that leaves nothing. Search, filters and the column menu appear above 10 rows (`SMALL_LIST` in `src/web/src/lib/list-state.ts`) or while one is in use. An empty list offers the button that creates the first record, as a `<DialogButton>`: its dialog stays when the list is no longer empty.
- A record's actions go in one `<ActionMenu>` (`src/web/src/components/action-menu.tsx`), "Actions for <name>", with destructive items last. A mutation without input goes through `<PreviewConfirmDialog>` (`src/web/src/components/preview-confirm-dialog.tsx`); one with input through `<FormDialog>` (`src/web/src/components/form-dialog.tsx`), which fills in and reviews in one dialog. Errors render with `<ProblemAlert>`.
- **The confirmation dialog is a setting per button.** `<PreviewConfirmDialog>`, `<FormDialog>` and `<InputActionForm>` take `confirm`. The default `"always"` shows the review first, and every example here keeps it. **You can change it in your app**: with `confirm="when-needed"` one press does it. The action is still previewed and executed with its token, and the dialog still opens when a business rule is broken, on any other warning, on a problem and when nothing would change. A `destructive` action always asks. Choose it for a frequent, harmless action that is easy to correct, such as completing a task; keep the dialog where the review tells the user something they need. Agents are not affected.
- Forms use the fields in `src/web/src/components/`: `<TextField>`, `<TextAreaField>`, `<ChoiceField>`, `<CheckboxField>`, `<DateField>`, `<DateTimeField>`, `<AmountField>`, and `<RecordPicker>`, which searches a paged query on the server (`skill:frontend-feature` has the table).
- A moment is shown in the app's time zone, never the browser's: `formatDay` and `formatMoment` (`src/web/src/lib/app-time.ts`) or `<RelativeTime>`, never `toLocaleString`.
- A review shows each change by its field name, in words. When a name or a value does not say enough, add words to `src/web/src/lib/change-labels.ts`.
- An icon button gets a `<Hint>` (`src/web/src/components/hint.tsx`) besides its `aria-label`.
- Pages update by themselves: `<LiveUpdates>` refetches what a change affects. Don't add a `refetchInterval` for data that raises domain events. Define every query in `src/web/src/api` and name the other types it shows in `alsoShows` (see "Client cache").
- Every page calls `usePageTitle`. A button that repeats per row gets an `aria-label` naming its row.
- Every entity a page shows offers its history: a record's own page with `<RecentChanges>` (`src/web/src/components/recent-changes.tsx`), a row in its menu (`historyItem`, `src/web/src/lib/history-item.tsx`) or as a `<HistoryButton>`. A new type gets a line in `src/web/src/lib/records.ts`, which names it on the Activity page and links to its records. A child entity passes its root's type and id plus a `filter` on its own id key, e.g. `{ key: 'certificateId', value: certificate.id }`.
- Call the Api only through the typed client (`src/web/src/api/client.ts`, `src/web/src/api/actions.ts`). Never hand-edit `src/web/src/api/schema.d.ts`; regenerate it with `npm run gen:api`.
- The `shadcn` MCP server starts at the repo root, where there is no `components.json`. Pass `registries: ["@shadcn"]` to its search and list tools, and run the commands it returns from `src/web`.
- Procedure: `skill:frontend-feature`. Use `skill:ui-ux-pro-max` only for UX and accessibility advice: its palettes, fonts, GSAP presets, generated tokens and `design-system/` files conflict with the rules above.
- **Refreshing the shadcn skill.** The official shadcn skill (`skill:shadcn`) is vendored in `.claude/skills/shadcn/`, not installed as a plugin, so it does not update by itself. To refresh it, run `npx -y skills add shadcn/ui --skill shadcn --agent claude-code --copy -y` from the repo root. Read the diff before committing; it is third-party content. `skills-lock.json` records the upstream commit. Its `npx shadcn@latest info --json` context command finds no `components.json` at the repo root, so run it from `src/web` when you need the project context.

## Docs-lookup rule

Before using any framework or third-party API, look it up. Never write it from memory.

1. .NET, ASP.NET Core, EF Core and Aspire: the Microsoft Learn MCP server (bundled with the `microsoft-docs` plugin).
2. OneOf, the MCP C# SDK, FluentValidation, Shouldly, shadcn/ui, Tailwind and TanStack: Context7 (`context7` in `.mcp.json`).
3. Then confirm against the installed package before building on it: the restored package in `~/.nuget/packages/<id>/<version>/` (XML docs or source), `src/web/node_modules/<package>`, or the tool's `-h`.

## dotnet-claude-kit overrides

dotnet-claude-kit is the base. Where it conflicts with this file, this file wins.

| Kit says | This template does |
|---|---|
| Hand-rolled `Result` / `Result<T>` | **OneOf** everywhere. Never introduce a `Result` type |
| FluentValidation via `ValidationFilter<T>` / Mediator `ValidationBehavior`, which throw `ValidationException` | FluentValidation run by the action registry with `ValidateAsync`, **never throwing**. Value objects own the rules through `MustBeValid` |
| Mediator / MediatR `IRequest` + handlers; `IEndpointGroup` endpoints; `/scaffold` for features | **The action registry.** One `[Action]`/`[Query]` class generates the HTTP + MCP + preview. Never hand-write endpoints or MCP tools for actions. **No `/scaffold`**: use `skill:add-action` |
| Domain events implement Mediator `INotification` | Our own `IDomainEvent`, delivered after commit through the transactional outbox to `IDomainEventHandler<T>` and `IEventPublisher` subscribers (see "Outbox and side effects"). Domain depends only on OneOf |
| Integration tests on Testcontainers Postgres | In-memory **SQLite** with real migrations for the fast suite; Testcontainers Postgres only in `tests/AppTemplate.Api.PostgresTests`, for provider behaviour. EF `InMemory` stays banned, as in the kit |
| Clean Architecture in 4 projects (Domain/Application/Infrastructure/Api) | **Domain + Api** (see the architecture map). Judge `/arch-check` against that map |
| Value objects validate in the constructor; positional records (public constructor) for value objects | `sealed` record with a private constructor + `Create` returning OneOf (golden rule 3). `ValueObjects_AreSealedWithoutPublicParameterizedConstructors` enforces it. Positional records stay fine for DTOs and inputs |
| Assertions with xUnit `Assert` | **Shouldly** only. No `Assert.*`, no FluentAssertions |
| `dotnet test` with VSTest options; piping into `hooks/post-test-analyze.sh` | **MTP commands**: `dotnet test --solution AppTemplate.slnx` or `--project … --filter …`; exit 8 = no tests matched. Don't pipe test output into the hook script (it isn't in this repo, and the pipe hides the exit code); read `dotnet test`'s own exit code, as `scripts/verify.sh` does |
| ProblemDetails for errors | Same, plus the required extensions `code`, `details`, `suggestion` and `traceId` |
| Aspire examples with `AddPostgres` / `AddNpgsqlDbContext` | `AddPostgres` in the AppHost, but `AddDbContext<AppDbContext, PostgresAppDbContext>` + `UseNpgsql` in the Api, not `AddNpgsqlDbContext` (it pools contexts, and `AppDbContext` takes `IModelContributor`s). See "Databases" |
| `/dotnet-init` to set up a project | **Never run `/dotnet-init`.** It overwrites `CLAUDE.md`, which must stay `@AGENTS.md` |
| (official `aspire` plugin) run `aspire agent init` | **Never run `aspire agent init`.** It writes hooks into user-level `~/.claude/settings.json`. The Aspire MCP server is already in `.mcp.json` |
| Async suffix on every async method; one type per file; `internal` by default | Action convention methods are named exactly `Load`, `Apply` and `Run`. An action file holds its input record and handler; validators are grouped in `<Aggregate>Validators.cs`. Handlers, inputs, validators and errors are `public` |
| `[Authorize]`/`[AllowAnonymous]` on every endpoint; `dotnet add package Mediator…` examples | Endpoints are generated, and the pipeline checks each action's `Permission` (see "Auth"). Never add Mediator or MediatR |
| HTTPS everywhere, no exceptions | Local dev runs over http through the AppHost's `http` profile (`ASPIRE_ALLOW_UNSECURED_TRANSPORT=true`). Production must terminate TLS |
| Branch prefixes `feature/`, `fix/`, `refactor/` | Conventional Commit types as branch prefixes: `feat/…`, `fix/…`, `refactor/…` |
| `/verify` or `dotnet build` + `dotnet test` before a PR | `scripts/verify.sh` is required: it also checks client drift and the web build |
| "Check AGENTS.md for the routing table / skill maps" | Use the skill map under "Adding a feature". There is no agent routing table; the kit's agents work as its plugin describes |

The edited kit rules in `.claude/rules/` (all except `performance.md`) carry the same overrides. Those with `paths` load only when you touch a matching file.

**Where the kit agrees, follow it** (skills `dotnet-claude-kit:ef-core`, `dotnet-claude-kit:testing`, `dotnet-claude-kit:opentelemetry`, `dotnet-claude-kit:logging`, `dotnet-claude-kit:modern-csharp`): DbContext as the unit of work with no repositories, `IEntityTypeConfiguration<T>`, no lazy loading, `.Select()` projections, never auto-migrating in production, xUnit v3, `FakeTimeProvider`, `IMeterFactory`, `[LoggerMessage]`, low-cardinality tags and strongly typed ids.

## Plugins and prerequisites

`.claude/settings.json` declares these plugins. After you trust this folder, Claude Code registers their marketplaces, but each developer installs the plugins once per clone: `claude plugin install <plugin>@<marketplace> --scope project` for each row, then `/reload-plugins`. Project scope enables them only in this repo's `.claude/settings.json`, which already lists them, so nothing changes in `~/.claude/settings.json` or in other repos. Never use `--scope user` (the default): it turns the kit's hooks on in every repo.

| Plugin | Marketplace (repo) | Use it for |
|---|---|---|
| `dotnet-claude-kit` | `dotnet-claude-kit` (`codewithmukesh/dotnet-claude-kit`) | General .NET skills, agents, commands, hooks, the `cwm-roslyn-navigator` MCP server |
| `aspire` | `aspire-skills` (`microsoft/aspire-skills`) | Aspire 17; `aspire-monitoring` for logs and traces. Wins over the kit's `aspire` skill |
| `dotnet` | `dotnet-agent-skills` (`dotnet/skills`) | C# LSP, `csharp-refactoring`, `dotnet-breaking-changes` |
| `dotnet-data` | `dotnet-agent-skills` (`dotnet/skills`) | `optimizing-ef-core-queries` |
| `microsoft-docs` | `microsoft-docs-marketplace` (`microsoftdocs/mcp`) | The Microsoft Learn MCP server and docs skills |

Install once per machine:

- **Podman**, the container runtime for the AppHost's Postgres and the Postgres tests: see "Databases".
- **Aspire CLI**, for the `aspire` MCP server: `curl -sSL https://aspire.dev/install.sh | bash`, or `dotnet tool install -g Aspire.Cli`.
- **Roslyn navigator**, for the kit's MCP server: `dotnet tool install -g CWM.RoslynNavigator`.
- **Context7 API key** (optional; raises rate limits). Context7 works without one. Keep the key in the `CONTEXT7_API_KEY` environment variable and never commit it. To use it, add a local-scope override of the same server: `claude mcp add --scope local --transport http --header "Authorization: Bearer $CONTEXT7_API_KEY" context7 https://mcp.context7.com/mcp`.

Other agents don't get the plugins. They still get this file, `.claude/rules/` and the repo-owned skills in `.claude/skills/`.

## Never run

- `aspire agent init`: writes telemetry hooks into the user-level `~/.claude/settings.json`, even with `--scope project`.
- `/dotnet-init`: overwrites `CLAUDE.md`.
- `git push --force`, `git reset --hard`, `rm -rf`, `pkill`: the kit's bash guard blocks them. Don't work around it.

## Databases

Postgres is the only runtime database: `Program.cs` registers `PostgresAppDbContext` with `UseNpgsql`. SQLite exists only for the fast test suite: `ApiFactory` swaps in `SqliteAppDbContext` on an in-memory connection. Everything injects the abstract `AppDbContext`.

- Each provider has its own migration set (`Data/Migrations/Postgres`, `Data/Migrations/Sqlite`). Add both with `scripts/add-migration.sh <Name>`; `ProviderModelTests` fails if one is missing or the two models differ.
- **Moments are stored in UTC**, whatever offset the caller sent: columns through `UtcMomentConverter`, event payloads through `EventJson`. The app's time zone, `Settings:TimeZone`, is for finding a moment ("midnight on 9 July") and for showing one; it never changes how one is stored.
- Configurations stay provider-neutral. Case-insensitive text is `.IsCaseInsensitive()`: `citext` on Postgres, `NOCASE` on SQLite (`src/AppTemplate.Api/Data/CaseInsensitiveText.cs`).
- Tests: almost everything belongs in the fast SQLite suite (`tests/AppTemplate.Api.Tests`). Put a test in `tests/AppTemplate.Api.PostgresTests` only when it checks behaviour that differs by provider: migrations, collations and column types, locking, concurrency. It uses one container per run; the migrations run once into a template database, and each test gets its own database cloned from it (`CREATE DATABASE … TEMPLATE`, `PostgresContainerFixture.CreateDatabaseAsync`). A test of the migrations themselves uses `CreateEmptyDatabaseAsync`.
- `scripts/verify.sh` runs the Postgres tests by default and fails with the setup command when no container runtime answers. `VERIFY_POSTGRES=0` skips them, and the run ends with `VERIFY INCOMPLETE: POSTGRES TESTS SKIPPED` instead of `VERIFY OK`.

**Podman setup, once per machine.** The AppHost (`ASPIRE_CONTAINER_RUNTIME=podman` in its launch profiles) and Testcontainers both use rootless Podman:

```bash
sudo apt-get install -y podman
systemctl --user enable --now podman.socket
podman pull docker.io/library/postgres:18.6   # optional: avoids a slow first pull timing out the AppHost
```

`scripts/verify.sh` sets `DOCKER_HOST=unix://$XDG_RUNTIME_DIR/podman/podman.sock` when it is unset and that socket exists. If the AppHost's `postgres` resource ends `FailedToStart` with `context deadline exceeded`, the image pull was too slow: pull it as above and run again. Local data lives in the Podman volume `apptemplate.apphost-<hash>-postgres-data`.
