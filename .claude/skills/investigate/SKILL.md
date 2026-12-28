---
name: investigate
description: Use when an action, query, request or test fails or behaves unexpectedly and the cause is not obvious. Debugging order is error code, traceId, trace, logs, then the failing test's captured spans and logs.
---

# Investigate a failure

Work in this order and stop as soon as the cause is clear. Each step narrows the next one. Do not change code until you can name the cause.

**No error, but an aggregate is in an unexpected state?** Start with its history: `get_history` with `aggregateType` (e.g. `Building`) and `aggregateId`. Each row shows which action changed it, when, through which channel, the caller's `reason` and the `traceId`. The rows are durable; the trace behind a `traceId` exists only while telemetry is retained. A row's `cause` says what set it off: `request` (a person or agent), `event` (a handler; `causedBy` is the earlier row), `job` or `external`. For a change nobody asked for, follow `causedBy` back, or call `get_history_chain` with its `correlationId` to see everything that one change set off, across records. Its `status.state` says whether more is to come, and the `steps` of a change show the handlers that have not finished or gave up, and the planned runs. Then continue at step 2 with that `traceId`. A state change missing from history means it bypassed the pipeline, which `StateChangeTests` should have caught.

**A side effect did not happen (a handler or publisher never ran, a webhook never arrived)?** Query `list_outbox_deliveries` with the aggregate's `aggregateType` and `aggregateId`. `pending` with a future `nextAttemptAt` is retrying (read `lastError`); `dead` gave up (read `lastError`, then fix and re-trigger through an action); `pending` with `attempts` 0 behind an earlier row of the same aggregate is waiting its turn. No row at all means the event had no subscriber when it committed: check the `AddEventHandler` / `AddEventPublisher` registration and `get_history` for the event. For a webhook (`webhook:<subscription id>`), check that `list_webhook_subscriptions` shows it with a matching event, that `Webhooks:AllowedHosts` is not empty, and that the event's record implements `IWebhookEvent` (`list_webhook_events` lists those that do); no webhook receives any other. A webhook row's `lastError` is `Webhook answered {status}.` when the receiver refused it (only 2xx counts; redirects are not followed). It is dead at once when the subscription was deleted or does not exist, or when its host is no longer in `Webhooks:AllowedHosts`. Each attempt's span, `outbox deliver {subscriber}`, links to the execute's `traceId`.

**Something that should happen by itself did not?** Query `list_scheduled_runs` with the record's `subjectType` and `subjectId`:

- No run: it was never planned, or was deleted 90 days after it finished. `get_history` of the record shows `schedule.run_planned` and `schedule.run_cancelled`.
- `needs_attention`: read `lastErrorCode` and `lastError`, solve it, then `retry_scheduled_run`. `schedule.cannot_run` means that this build has no such action, input version or group; the startup log names it.
- `planned` with a past `dueAt`: with a `nextAttemptAt` in the future it waits for its next attempt. Otherwise the group is stopped or its limit is reached (`list_schedule_groups` shows both), the worker is off (`Scheduler:WorkerEnabled`), or another run of the same record comes first. The meter `scheduler.overdue` shows how many wait.
- `paused`: the record is paused; `resume_schedule` ends that, and `get_history` shows who paused it.
- `done`: it ran, perhaps without a change to make. The chain of the planning change (`get_history_chain`) shows what it did.

**An open page does not show a change until it is reloaded?** Check in this order:

1. The `/api/changes` request in the browser's network tab. It must be open, with `changes` while things change and a `ping` after 20 seconds without any other event. Closed, or no events at all: a proxy buffers it, or the browser has used its 6 HTTP/1.1 connections for this host on other tabs.
2. `get_history` for the aggregate. No row means no commit, or a change outside the pipeline.
3. The user's access: the type's `[ReadPermission]` and, for a grouped type, the `AccessGroups` and `PreviousAccessGroups` of the change's `History` row (space-separated). A hint reaches the users of any of these groups, and nobody else but administrators.
4. The meter `live_updates.lag` and the log line `Reading changes for live updates failed`. Lag is the time from the change until a poll found it, so high lag means a slow transaction or late polls (a busy instance or database). A change is missed only when its transaction committed after the feed's position had passed its row, which takes longer than `LateCommitWindow` (5 s).

## 1. Read the error `code` (and `details`, `suggestion`)

Every error is ProblemDetails JSON, on HTTP (`application/problem+json`) and on MCP (`isError: true`), with `code`, `details`, `suggestion` and `traceId`. The code tells you which layer failed:

| Code | Layer | Where to look |
|---|---|---|
| `auth.required` | No signed-in user; checked before the input is read | No cookie or `X-Dev-User` header on `/api`, an expired session, or a session whose user is gone (the database was reset). `GET /api/auth/session` says who the caller is |
| `auth.forbidden` | The user's roles do not grant the permission | `details.permission` and `details.roles`; the table is `src/AppTemplate.Api/Auth/RolePermissions.cs`, and `get_history` with `aggregateType: "User"` shows who changed the roles. `get_history` and `check_rules` also need the aggregate's `[ReadPermission]` |
| `auth.record_forbidden` | The user may do this to other records, but is in none of this record's access groups | `IAccessGroups` for the user, and the record's `AccessGroups` (none means administrators only). With the default `IAccessGroups`, only administrators are let in |
| `auth.insufficient_scope` | The roles are enough, but the agent's connection has too few scopes | `details.requiredScope`; in Development, the `X-Dev-Scope` header |
| `request.malformed` | JSON body did not bind to the input record | `details.path` is the JSON path that failed (a non-GUID string for a `Guid`, an array body, an empty body), or the name of a wrong `X-Dev-*` header |
| `request.not_found` | No such route or tool | The action name is wrong or not registered; check the `[Action]`/`[Query]` name and that the app started without `ActionRegistrationException` |
| `validation.failed` | The input's `AbstractValidator` | `details.fields[]` lists `{ field, code, message, suggestion }`; the field code names the VO rule (`building_name.too_long`) or validator (`building_id.not_empty`) |
| `<area>.<code>` (for example `building.name_taken`) | Domain rule, returned from `Load`/`Apply`/`Run` | The `AppError` record with that code in `src/AppTemplate.Domain/`; `git grep -n '"building.name_taken"'` finds it |
| `preview.token_invalid` | Token signature | Token edited or truncated, or the signing key changed (AppHost parameter `preview-signing-key`, config `Preview:SigningKey`) |
| `preview.token_mismatch` | Token was issued for another action, other input or another user | Execute must send exactly the previewed input plus `previewToken`, signed in as the user who previewed |
| `preview.expired` | Token older than its lifetime (300 s default) | Preview again |
| `preview.stale` | Execute no longer matches the preview | `details.reason`, below |
| `preview.already_executed` | A create token was executed twice | Not a bug in the caller's data; query to confirm the first execute |
| `internal.unexpected` | An exception | The detail is hidden on purpose; go to the logs (step 4) with the `traceId` |

`preview.stale` `details.reason` (also the span tag `preview.stale_reason`), set in `src/AppTemplate.Api/Actions/ActionPipeline.cs`:

| Reason | Meaning | Usual cause |
|---|---|---|
| `version_changed` | The aggregate's `Version` moved since the preview | Someone else changed it; preview again. If nobody did, check that `Version` is a concurrency token and not modified by your code |
| `domain_error` | `Load` or `Apply` now returns an error | `details.cause` holds `{ code, message }` of that error |
| `changes_differ` | Same versions, but `Apply` produced a different change set, side effects or warnings | Non-determinism in the handler or domain: `DateTime.UtcNow`, `Guid.NewGuid()`, unordered collections. Use `ctx.Time` and `ctx.NewId()` |
| `concurrent_write` | `SaveChanges` threw `DbUpdateConcurrencyException`, or hit a unique index | A real race between two executes; preview again |

## 2. Take the `traceId`

The body's `traceId` equals the `X-Trace-Id` response header, which every HTTP response carries, including successes. In the UI, `<ProblemAlert>` shows it as "trace …". For a successful but wrong result, read the header: `curl -si -X POST http://localhost:5180/api/queries/list_buildings -H 'X-Dev-User: alice' -H 'Content-Type: application/json' -d '{}' | grep -i x-trace-id`.

## 3. Find the trace

With the AppHost running (`dotnet run --project src/AppTemplate.AppHost`):

- **Aspire MCP** (`aspire` in `.mcp.json`, which runs `aspire agent mcp`): ask it for the traces and structured logs of resource `api`, filtered by the trace id. `aspire:aspire-monitoring` covers its tools. Never run `aspire agent init`.
- **Aspire dashboard** (`http://localhost:15165`; the AppHost console prints the login link): Traces, then search for the trace id.

Each action phase is one span on ActivitySource `AppTemplate.Actions`, named `action {name} {phase}` with phase `preview`, `execute` or `query`, for example `action rename_building execute`. Tags (`src/AppTemplate.Api/Actions/Telemetry/ActionTelemetry.cs`):

| Tag | Value |
|---|---|
| `action.name` | `rename_building` |
| `action.phase` | `preview`, `execute` or `query` |
| `action.outcome` | `success`, or the error code (`building.name_taken`, `preview.stale`, `internal.unexpected`) |
| `aggregate.type` | CLR type of the loaded aggregate (`Building`); missing when `Load` failed |
| `aggregate.id` | its key |
| `preview.stale_reason` | only on `preview.stale` |
| `user.id` | the calling user; missing when nobody is signed in or the system calls |

An exception sets span status `Error` and outcome `internal.unexpected`. EF Core child spans show the SQL that ran. The `AppTemplate.Actions` Meter records `app.actions.calls` and `app.actions.duration`, tagged with `action.name`, `action.phase` and `action.outcome`. Use it to see whether a failure is new or frequent.

## 4. Read the logs for that trace

- A failed phase logs one warning (`src/AppTemplate.Api/Actions/Telemetry/ActionLog.cs`): `Action {ActionName} {Phase} failed with {ErrorCode} (traceId {TraceId})`.
- An exception is logged once, with its stack trace, by the host's exception handler under the same trace id. This is the only place `internal.unexpected` details appear.
- Through the Aspire MCP or the dashboard's Structured logs page, filter by the trace id. Console logs of the `api` resource show startup failures such as `ActionRegistrationException`, which lists every registry rule violation.

## 5. Reproduce in a test and read its output

Write or run the narrowest failing test (`skill:tdd`):

```bash
dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~RenameBuildingTests"
```

Check `$?`: 0 is pass, 2 is test failures, 8 is "no test matched the filter" (fix the filter, it is not a pass).

`ApiTestBase` (`tests/AppTemplate.Api.Tests/Infrastructure/ApiTestBase.cs`) writes every request to the test output, which is printed when the test fails. Example (abridged; ids and timings vary):

```
POST /api/actions/rename_building -> 409
trace 4bf92f3577b34da6a3ce929d0e0e4736: 2 span(s)
  [Microsoft.AspNetCore] POST /api/actions/rename_building (12.3 ms, Unset)
  [AppTemplate.Actions] action rename_building execute (8.1 ms, Unset)
      action.name = rename_building
      action.phase = execute
      aggregate.type = Building
      aggregate.id = …
      preview.stale_reason = version_changed
      action.outcome = preview.stale
{"type":…,"code":"preview.stale",…}
```

Host logs go to the same output through `TestOutputLoggerProvider`, including exception stack traces. `ShouldFailWith` prints the response body in its failure message.

Common test-only causes:

- Exit 8 or "0 tests": the filter does not match a class or method name.
- `404 request.not_found` for a real action: the test class uses fixtures (`ApiFactory` default) while the action is real, or the name is misspelled. Feature tests derive from a base with `includeFixtures: false`.
- `PersistenceTests.Model_AfterMigrations_HasNoPendingChanges` fails: a model change has no migration (`skill:ef-core`).
- `CoverageTests` fails: a declared error code has no `[Covers]` test; its message lists `action code` pairs.
- `OpenApiSnapshotTests` fails: run `scripts/update-openapi.sh`.

## When you have the cause

Write a failing test that pins it, fix it at the narrowest layer (domain rule, validator, handler, mapping), rerun that test, then finish with one `scripts/verify.sh`, which must print `VERIFY OK`. For an intermittent failure, repeat the test as often as it takes to trust the fix.
