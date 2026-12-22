<img src="assets/icon.svg" width="64" height="64" alt="">

# ai-native-app-template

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
