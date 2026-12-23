# Durable scheduler: design

Date: 2026-12-20. Status: **awaiting approval**. Do not build it before the project owner approves it. The next step is then `superpowers:writing-plans`. Check the design against the current code first: it was written before later changes to lists, history and the web app.

## Context

The template can react to what already happened (the outbox), but it cannot say "run this action at time X". Any app with reminders, deadlines, expiry or follow-ups needs that. Waits last days to years, for very many records at once, and survive restarts and deploys. This repo is public, so examples stay neutral: Projects, an order, a support ticket.

**Decided by the user (2026-12-19 and 2026-12-20)**

1. Our own table and worker beside the outbox.
2. Only actions, in code, plan runs. People and agents can see, cancel, move and pause them. There is no general `schedule_action` tool.
3. Each planned run declares what a pause does to its date. There is no default.

Everything marked **(my call)** was not discussed. Please check those points.

## Goals

- A run is saved together with the change that plans it, or not at all.
- A run takes effect at most once, also with several instances and after a crash.
- After downtime or an emergency stop, overdue runs start at a set pace.
- Everyone can see what is planned for a record, when, and why on that date.
- A run that cannot proceed ends with a person seeing it. It never disappears silently.

## Non-goals

- Workflow definitions and business calendars. Those belong to the app.
- Recurring jobs. They come later, on the same table: a finished run plans the next one.
- Start times exact to the second. A run starts at its due time or soon after.
- Scheduling queries, or code that is not an action.
- A framework rule for "too late to be useful". The action checks that itself when it runs (my call).

## Approaches

| Approach | Trade-off |
|---|---|
| **Own table and worker** (chosen) | The run is marked done in the same save as its effect. No new dependency. We maintain it. |
| Quartz.NET 4 plus own table | Brings recurring jobs and clustering, and can join our transaction. It marks a job done separately from our save, so we would still need our own run row, and two records of each wait. |
| Workflow engine (Temporal) | Strongest for long processes in code. Needs a server, is not saved together with the business change, and waiting code must stay replayable across deploys. |
| A due time on `OutboxDeliveries` | Rejected. The claim blocks a row while an earlier row of the same subscriber and aggregate is unfinished, so a long wait would block later deliveries. |

Hangfire, TickerQ, Wolverine, MassTransit, Dapr, Durable Task, Elsa and pg_cron were compared as well. The comparison table with sources goes into the spec.

## The design

### 1. Planning a run

Inside `Apply`, after the domain method succeeds:

```csharp
await ctx.Schedule(project, new ArchiveProjectInput(id), new()
{
    Purpose = "archive",
    Due = Due.At(input.ArchiveAt),          // or Due.After(14 days), or Due.Local(date, time, "Europe/Brussels")
    Why = "Archive date chosen for the project",
    Group = ScheduleGroups.Housekeeping,
    OnPause = OnPause.KeepDate,             // or OnPause.MoveDate; required
});
await ctx.CancelRuns(project, "archive");   // a later action, when the reason is gone
```

- The target action must carry `[Schedulable(version)]`. The registry reports a missing mark.
- The preview lists the planned or cancelled runs as ordinary changes. Confirming the action therefore confirms the run.
- **The due time must not make the preview stale.** `Due.After` depends on the clock, and the token binds every change. The token therefore carries the preview's time, and execute uses that time for dates, just as `ActionContext.NewId` already replays ids.
- The input is validated when planned. Invalid input there is a programming error and fails the call. When the run starts, the input is validated again and all business rules and domain checks apply, because months may have passed.
- `CancelRuns` never cancels the run that is currently executing.

### 2. Data

One aggregate root, `Schedule`, per record (`src/AppTemplate.Domain/Scheduling/`). It holds the subject's type and id, whether it is paused, and its `ScheduledRun` children (my call). One root per record means that a pause also covers runs planned during the pause, and `get_history` gives one timeline.

`ScheduledRun` columns:

| Group | Columns |
|---|---|
| What | `Action`, `InputVersion`, `Input` (JSON) |
| Why | `Purpose`, `Why`, `DueRule` (for example "14 days after 2026-12-20") |
| When | `DueAt` (an instant), optional `LocalTime` and `TimeZone`, `OnPause`, `PausedAt` |
| State | `Planned`, `Paused`, `Done`, `Cancelled`, `NeedsAttention` |
| Bookkeeping | `Group`, `ReadyAt`, `FirstStartedAt`, `Attempts`, `LeaseUntil`, `LastError`, `CompletedAt`, `ExecutionId` |

- `ReadyAt` starts equal to `DueAt` and moves on a retry. `DueAt` stays the date people see.
- Bookkeeping columns stay out of the preview's change set, as `Version` does today.
- Only the pipeline changes state. A new `ScheduledRunStore` in `Data/` changes bookkeeping and deletes old finished runs. `StateChangeTests` allows it by name, as it does `OutboxStore`.
- The claim uses a partial index on `(Group, ReadyAt)` for planned runs, so finished and paused rows cost nothing.
- Events: `schedule.run_planned`, `run_cancelled`, `run_moved`, `paused`, `resumed`, `run_needs_attention`, `run_retried`. Payloads hold no input, because the input may be sensitive.

### 3. Running

`SchedulerWorker` follows `OutboxWorker`: claim with a lease (`FOR UPDATE SKIP LOCKED` on Postgres), then run. It claims at most one run per record at a time, oldest `ReadyAt` first.

The run goes through `ActionRunner` as the system, carrying its run id. In `ActionPipeline.ExecuteCoreAsync`, after the change set is hashed, the pipeline loads the run, checks that it is still planned and belongs to this attempt, and marks it done **in the same `SaveChanges`**. Consequences:

- A crash before the save leaves no effect, and the lease expires. A crash after the save leaves a finished run. There is no state in between.
- `Schedule.Version` is a concurrency token. A cancel and a run that race cannot both commit: the loser gets `preview.stale`.
- An action that changes nothing still saves, so the run is marked done.
- Outside effects such as a message go through the outbox as today. That delivery is still at least once, so receivers must be idempotent.

### 4. When a run does not succeed

| Outcome | What happens |
|---|---|
| Exception, timeout or lost lease | Retry with the outbox's backoff; after 10 attempts, `NeedsAttention` |
| `preview.stale` from a concurrent write | Try again shortly; the run's state is read first |
| `rule.blocked` or a soft rule, with `retryAfter` | Wait until then, without counting an attempt. More than 30 days past `DueAt`: `NeedsAttention` (my call) |
| The same without `retryAfter`, and any other domain or validation error | `NeedsAttention` at once |

- The system never overrides a soft rule, as today.
- `NeedsAttention` is set by an action that is not exposed over HTTP or MCP (a new `Internal` flag on `[Action]`, my call). It therefore raises an event, and an app can notify somebody through a handler.
- A person then retries the run, moves it, cancels it, or performs the action themselves with an acknowledgement and cancels the run.

### 5. Pause and resume

- `OnPause.MoveDate`: new date = resume time + the waiting time that was left. Due 20 March, paused 10 March, resumed 30 March gives 9 April. A run that was already overdue becomes due at once.
- `OnPause.KeepDate`: the date stays. If it has passed, the run is due at once, within its group's limit.
- The resume preview shows every new date.

### 6. Groups, limits and emergency stop

- A group is declared in code with a required maximum per hour and, optionally, per day. No group can therefore start an unlimited burst by accident (my call).
- The limit always applies, so it also spreads the catch-up after downtime. It counts a run's first start, over a rolling window, and holds across instances: claims are serialised per group.
- `stop_schedule_group` prevents new starts. A run that is already executing finishes. Dates do not move.
- `release_schedule_group` resumes at the normal limit. Its preview shows how many runs are overdue and how long they will take.

### 7. Time

- A stored due time is always an exact instant.
- `Due.Local` converts a date, time and IANA zone. A time skipped by daylight saving moves forward by the gap; a time that occurs twice uses the first one (my call). The zone is always explicit.
- A moved run with a local time goes to the next occurrence of that time, so a 09:00 reminder never becomes one at 03:17.
- **The calendar seam:** an app calculates its own date, such as "5 working days", and passes `Due.At(instant, rule)`. When the framework itself moves a date on resume, it asks an optional `IDueDateAdjuster`, where the app can skip a holiday.

### 8. Deploys

- The run stores the action name and input version. `[Schedulable(2)]` with an older stored version needs an upgrade step from version 1 to 2, working on JSON. `FormerNames` covers a renamed action.
- A test compares each schedulable input with a committed snapshot. It fails when the input changes without a new version and an upgrade step.
- At startup the app logs an error for every open run it can no longer run, so the problem shows at deploy time and not months later. `list_scheduled_runs` marks them too. When due, they go to `NeedsAttention`; input is never guessed.

### 9. Actions, queries and permissions

| Permission | Operations | Roles (my call) |
|---|---|---|
| `schedule.read` | `list_scheduled_runs`, `list_schedule_groups` | viewer, member, admin |
| `schedule.manage` | `cancel_scheduled_run`, `move_scheduled_run`, `retry_scheduled_run`, `pause_schedule`, `resume_schedule` | member, admin |
| `schedule.control` | `stop_schedule_group`, `release_schedule_group` | admin |

- Runs of a record also need that record's `[ReadPermission]`, as `get_history` does.
- `list_scheduled_runs` filters by record, state, group and overdue. It shows the date, the rule behind it, the reason and the last error.
- Bringing a run forward to now is `move_scheduled_run`. The group limit still applies.

### 10. Example, web app, telemetry

- **Example:** `schedule_project_archive(projectId, archiveAt)` plans `archive_project`. Archiving by hand cancels the planned run. Open tasks break the existing hard rule, which shows the `NeedsAttention` path.
- **Web:** a `/schedule` page with filters in the URL, a group section for administrators, and a "Planned" panel on the project page. Changes go through `<PreviewConfirmDialog>`.
- **Telemetry:** a span per run linked to the trace that planned it; metrics for outcomes, lateness, overdue runs and runs that need attention.
- Finished runs are deleted after 90 days (my call). History keeps the events.

## Needed from the other threads

- **History causes:** a cause "scheduled run" with the run id, and a way to reach the execution that planned it. Until it exists, the run writes its id and `Why` in `reason`.
- **Runtime settings:** override a group's limits, the attempts and the 30-day wait without a deploy. Until then they come from code and the `Scheduler` configuration section.

Neither blocks the start of this work.

## Build order

Auth pull requests 17, 18 and 14, which this waited for, are merged. Pull request 17 changed `ActionPipeline` and added the unique-violation handling that two parallel first plans for one record need.

1. **Core:** aggregate, `ctx.Schedule` and `CancelRuns`, done in the same save, worker, group limits, failure paths, input versions, list, cancel, move, retry, and the example.
2. **Control:** pause and resume, stop and release.
3. **Web app.**

Each part ends green and updates `AGENTS.md` and the skills `add-action`, `change-action-contract`, `tdd`, `investigate` and `remove-example`.

Main files: `Actions/ActionPipeline.cs`, `ActionRunner.cs`, `ActionContext.cs`, `ActionAttribute.cs`, `ActionRegistry.cs`, `Actions/Preview/PreviewToken.cs` and `ChangeSetReader.cs`, `Auth/RolePermissions.cs`; new `Actions/Scheduling/`, `Data/ScheduledRunStore.cs`, `Features/Scheduling/` and `Domain/Scheduling/`. Reuse the claim, lease and settle pattern of `Data/OutboxStore.cs` and `OutboxProcessor.Backoff`.

## Verification

- **Fast suite (SQLite):** the worker is off. A helper `RunScheduledAsync()` runs everything due after `Factory.Time` is advanced. Framework tests use the Note fixture. They cover a failed or stale execute that plans nothing, every row of the outcome table, both pause behaviours, limits after a long gap, daylight-saving days, upgraded and unknown inputs, and a run that cancels its siblings. Each new action has `[Covers]` tests.
- **Postgres suite:** two workers never run one run twice; the group limit holds with two workers; cancel against run has one winner; a worker stopped before the save is recovered; the claim uses its index with 1,000,000 waiting rows.
- **By hand:** plan an archive in the running app, restart the AppHost, and see it run once.
- `scripts/verify.sh` prints `VERIFY OK`.

## Risks

- **Every execute path passes through the changed pipeline.** Keep the run branch small, and test that normal calls behave as before.
- **A busy record:** two actions that plan for the same record at once conflict, and one caller must preview again.
- **A limit set too low** builds a backlog. The overdue metric and the group list show it.

## Left to the builder

Type and file names within the conventions, poll interval, batch size and parallelism, how claims are serialised per group, the shape of the upgrade step, and commit boundaries.
