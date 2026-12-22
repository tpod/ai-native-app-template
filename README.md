<img src="assets/icon.svg" width="64" height="64" alt="">

# ai-native-app-template

> [!WARNING]
> **Work in progress.** Contracts, database migrations and conventions still change without notice. There is no real sign-in provider yet, so the app does not start in production. See the [todo list](#todo) for what is missing.

A full-stack .NET 10 + React template for apps that AI agents both **build** and **use**.

- **Coding agents** add features. The conventions are strict and enforced by tests, so an agent can follow them without guessing. [`AGENTS.md`](AGENTS.md) is the manual.
- **Runtime agents** operate the running app through its MCP server. Every feature is an MCP tool for them as well as an HTTP endpoint for the web UI.

## The core idea

You define a feature once, as one class:

```csharp
[Action("rename_project", "Rename an active project.")]
public sealed class RenameProject : IMutation<RenameProjectInput, Project> { /* Load, Apply */ }
```

The action registry turns that class into HTTP endpoints, an MCP tool, an OpenAPI operation and a typed TypeScript client. Nobody hand-writes endpoints or MCP tools, so no feature can exist for the UI but not for agents.

## Opinionated decisions

| Decision | Why |
|---|---|
| **Preview → confirm → execute for every mutation** | An agent shows a human exactly what will change before anything is saved. The signed token binds the input, the aggregate versions and the change set, so execute commits only what was previewed, or fails with `preview.stale`. |
| **The preview runs the real domain method and reads EF's change tracker, then discards it** | No action has preview code of its own, so the preview can't drift from the real behavior. Rolling back a transaction was rejected because SQLite's single writer would make every preview block writes. |
| **Aggregates are the consistency boundary, with a `Version` concurrency token** | Child entities change only through their root, and concurrent writes surface as stale previews, not lost updates. |
| **Behavior lives on the aggregate; actions only load data** | No public setters. A database-dependent check, such as name uniqueness, is loaded by the action and passed in as data, so the domain stays pure and easy to test. |
| **Value objects own their rules; strongly typed ids** | `Create` returns `OneOf<Vo, ValidationError>`, so an invalid value can't exist. FluentValidation calls `Create` and never throws. |
| **OneOf, never exceptions or a `Result` type** | Every failure is visible in the type, and the error type arguments become the action's declared error codes. |
| **Domain events describe business facts, delivered through an outbox** | `ProjectRenamed`, not "row updated". Events appear in the preview, are stored in history, and reach handlers and publishers through outbox rows committed with the change: at least once, retried, in order per aggregate. |
| **Business history in the same transaction** | Every committed event becomes an append-only row with the action, the channel, the trace id and an optional caller `reason`. Through `get_history` and `list_activity`, or the Activity page and the history of every record in the UI, an agent taking over work, or one debugging, can see what happened and why without reconstructing it. |
| **Every state change goes through an action and raises an event** | That keeps history, validation, stale checks and telemetry complete. Jobs and imports call actions too. |
| **Business rules are code, with a named source** | A rule someone outside the code decided, such as a law or a manager's decision, is one typed object beside its aggregate, with its owner, validity and sources. The aggregate enforces it, so every caller meets it. Hard rules block. Soft rules warn and need the rule named plus a reason, which history keeps. In-process code can never override. Git is the version history. There is no rules engine or DSL. The build fails when a rule has no source or no test. |
| **Errors are ProblemDetails with `code` and `suggestion`** | Agents act on a stable code and a next step, never on prose. HTTP and MCP return the same JSON, with a `traceId`. |
| **EF Core `DbContext` is the unit of work; no repositories, no Mediator** | Repositories hide EF features and add nothing. The action registry replaces request handlers. |
| **Postgres at runtime, provider details in `Data/`** | Local runs use the same database as production: the AppHost starts Postgres on rootless Podman. Configurations stay provider-neutral and each provider context translates them. Migrations apply automatically only in development. |
| **Two projects: Domain + Api** | Domain references only OneOf. Clean Architecture's four layers add ceremony without value here. |
| **Fast integration tests on in-memory SQLite, provider tests on Postgres** | The fast suite needs no container and no EF InMemory; a small Testcontainers project covers what differs on Postgres, cloning one migrated template database per test. Every action needs tests for its happy path, each of its error codes and the stale case. |
| **Architecture tests enforce the rules** | Layering, banned types, error-code format and test coverage fail the build, not a code review. |
| **The sign-in provider says who; the app says what they may do** | Every action names the permission it needs, and the app's own database says who has which roles. People and agents meet the same check, and changing the provider never touches a permission. |
| **Development signs in without a password** | Type a name, pick roles, and you are in; an agent on `/mcp` needs nothing at all. It exists only in Development: the app refuses to start with it anywhere else. Real providers come next, so until then the app does not start in production. |

## Quick start

```bash
dotnet run --project src/AppTemplate.AppHost   # Aspire: API, MCP, web UI, dashboard
scripts/verify.sh                              # build, tests, client drift, web checks; must print VERIFY OK
```

The API is at `http://localhost:5180`, MCP at `/mcp` and OpenAPI at `/openapi/v1.json`.

## Stack

.NET 10, ASP.NET Core, EF Core, Aspire, the MCP C# SDK, FluentValidation, xUnit v3 and Shouldly. React, Vite, TypeScript, Tailwind v4, shadcn/ui and TanStack Query/Table.

## Make it yours

Coding agents get step-by-step recipes as skills in `.claude/skills/`:

- `rename-template`: rename the template to your product.
- `remove-example`: delete the Projects example.
- `event-storming`: discover and model your domain first, from research and your own schemas, code and docs, into a Brandolini specification.
- `add-aggregate`, `add-action`: build your own domain.

## Todo

Sizes are rough: **S** small, **M** medium, **L** large. Within a group, the first items matter most.

### In progress

- [ ] **Encrypted browser cache**: show pages from the last visit at once, encrypted per user. Built; review findings are being fixed.
- [ ] **TypeScript 7** upgrade ([#5](https://github.com/tpod/ai-native-app-template/pull/5)).

### Designed, not built

- [ ] **Runtime settings** (L): business values that administrators change through actions, with history, start dates and a `/settings` page. Business rules read their numbers from them. The plan is written.
- [ ] **Durable scheduler** (L): an action plans another action for a later time, saved with the change that plans it. People and agents can see, move, pause and cancel planned runs.
- [ ] **Recurring and background jobs** (M): built on the scheduler.
- [ ] **The cause of every change in history** (L): what triggered a change, and the whole chain of changes that followed from it.
- [ ] **Try the `add-access-groups` skill** on teams and projects, and fix the faults already found in it: the `AssignTo` example, who may share with which team, and errors that reveal a hidden record.

### Needed for production

- [ ] **Real sign-in for people and agents** (L):
  - [ ] OpenID Connect with presets for Keycloak, WorkOS and Entra ID, and a skill to choose one
  - [ ] OAuth for MCP clients
  - [ ] the first administrator from configuration
  - [ ] optional mapping of provider groups to roles
  - [ ] secure cookies behind a proxy that terminates TLS
- [ ] **Deployment path** (M): container image, example deploy workflow, a separate migration step, persisted and shared Data Protection keys.
- [ ] **Licence file** (S).
- [ ] **Error boundary in the web app** (S): one failing page must not blank the whole app.
- [ ] **Personal data in history** (L): erase it on request, although history is append-only.
- [ ] **History retention** (M): prune or archive old rows.
- [ ] **Unique index for project names** (S): two creates at the same moment can both succeed today.

### Cheaper features

- [ ] **Typed execute results** (M), and integers as `number` instead of `number | string` in the TypeScript client.
- [ ] **Complete input kit** (M): number, date, date and time, select, multi-select, switch, multi-line text.
- [ ] **Record picker** (M): choose a related record with search on the server.
- [ ] **Validation while typing** (M), from the limits of the value objects.
- [ ] **Forms generated from the input record** (L).
- [ ] **More list filters** (M): date and number ranges, yes/no, belongs to a record.
- [ ] **Admin console generated from the action registry** (L).

### Common product needs

- [ ] **File upload and download** (L).
- [ ] **Email from domain events** (S).
- [ ] **Change many records at once** (L): needs its own design for preview and confirmation.
- [ ] **Security per property** (L): hide or lock single fields by permission.
- [ ] **Tenancy as a skill** (L).
- [ ] **Assistant inside the app** (L): uses the preview as its approval step.

### Small wins

- [ ] **Access overview page** (S): which role may do what.
- [ ] **"New version available" notice** (S) in the web app.
- [ ] **API reference page in development** (S), with Scalar.
- [ ] **MCP hints** (S): mark tools as idempotent and open-world where that is true.
- [ ] **Demo data command** (S) that goes through actions.

### Help for projects made from the template

- [ ] **Upgrade route** (M): changelog, version stamp and an `upgrade-template` skill.
- [ ] **Roslyn analyzers for the golden rules** (M): errors while typing instead of in the tests.
- [ ] **`dotnet new` template with options** (M).
- [ ] **Test `remove-example` on a fresh clone** (S), from start to `VERIFY OK`.
- [ ] **Finish `rename.sh`** (S): a new `UserSecretsId` and the npm package name.

### Loose ends

- [ ] Give aggregate types a stable name in history, so that renaming a class does not orphan its rows.
- [ ] Filter the history of a child entity on the server.
- [ ] Return `request.method_not_allowed` for a wrong HTTP method.
- [ ] Document or support a web app hosted on another origin than the API (CORS).
- [ ] Protect a business rule that counts rows no aggregate owns against concurrent writes.
- [ ] Keep keyboard focus when the pager disappears.
- [ ] Test switching users in two tabs of one browser.
- [ ] Find out whether `Worker_HangingReceiver_DoesNotDelayOtherWebhook` is flaky.
- [ ] Go through the older [v1 follow-ups](docs/superpowers/2026-11-20-template-v1-followups.md); some are already fixed.

### Ideas, not decided

- **Approval:** a second person approves an action, an approval inbox for agents, confirmation enforced by the server.
- **Agents:** MCP Apps, API keys and service accounts.
- **Users:** custom roles at runtime, disabling and deleting users, linking a second sign-in.
- **Lists:** saved views, export, a dashboard, resizing and reordering columns, full-text search and search indexes.
- **Events:** pausing and updating webhooks, rotating their secrets, replaying past events, a ready-made message broker publisher.
- **Undo** for actions that can be reversed.
- **Sync engine**, only if searching across records in the browser is needed.
