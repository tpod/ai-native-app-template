# Durable scheduler: design

Date: 2026-12-20, revised 2026-12-28. Status: **approved by the project owner on 2026-12-28**. **Built**; `AGENTS.md`, "Scheduled runs", describes how it works now. Plans: [1, core](../plans/2026-12-28-durable-scheduler-1-core.md), [2, control](../plans/2026-12-28-durable-scheduler-2-control.md), [3, web](../plans/2026-12-28-durable-scheduler-3-web.md).

## Context

The template can react to what already happened (the outbox), but it cannot say "run this action at time X". Any app with reminders, deadlines, expiry or follow-ups needs that. Waits last days to years, for very many records at once, and survive restarts and deploys.

**Decided by the user (2026-12-19 and 2026-12-20)**

1. Our own table and worker beside the outbox.
2. Only actions, in code, plan runs. People and agents can see, cancel, move and pause them. There is no general `schedule_action` tool.
3. Each planned run declares what a pause does to its date. There is no default.

Everything marked **(my call)** was proposed by the author and approved with the design.

**What the revision changed**, because `main` changed:

| Before | Now | Why |
|---|---|---|
| A `Schedule` aggregate per record | Runs belong to the record they are about, which raises their events | Access groups. A separate aggregate would show the runs of a repair, and their history, to people who may not see the repair |
| The token carries the preview's time | A due time that follows the clock is shown as "when saved" | The framework now does this for every moment (`[WhenSaved]`). The old way fails for a due time that the domain calculates from the clock |
| The run id is written in `reason` | A recorded cause of kind `schedule` | Causes are built |
| Group limits in code or configuration | Group limits are runtime settings | Settings are built |
| A hidden action marks a run that needs attention | A normal action with a permission | `seed_setting` works this way, so no new flag is needed |
| Example `schedule_project_archive` | A repair that nobody answers closes by itself | Projects is gone |

## Goals

- A run is saved together with the change that plans it, or not at all.
- A run takes effect at most once, also with several instances and after a crash.
- After downtime or an emergency stop, overdue runs start at a set pace.
- Everyone who may see a record can, with `schedule.read`, see what is planned for it, when, and why on that date.
- A run that cannot proceed ends with a person seeing it. It never disappears silently.

## Non-goals

- Workflow definitions and business calendars. Those belong to the app.
- Recurring jobs. They come later, on the same table: a finished run plans the next one. That design must decide where a cause chain ends, or a daily job makes one endless chain.
- Start times exact to the second. A run starts at its due time or soon after.
- Scheduling queries, or code that is not an action.
- A framework rule for "too late to be useful". The action checks that itself when it runs (my call).
- Escalation, reminders and planned tenancies in the housing example. They are step 3 of its [design](2026-12-23-housing-example-design.md) and will use this.

## Anti-goals

- A run, its reason or its input that reaches somebody who may not see the record.
- A second copy of a record's access groups that can go out of date.
- A confirmed preview that goes stale only because time passed.

## Approaches

| Approach | Trade-off |
|---|---|
| **Own table and worker** (chosen) | The run is marked done in the same save as its effect. No new dependency. We maintain it. |
| Quartz.NET 4 plus own table | Brings recurring jobs and clustering, and can join our transaction. It marks a job done separately from our save, so we would still need our own run row, and two records of each wait. |
| Workflow engine (Temporal) | Strongest for long processes in code. Needs a server, is not saved together with the business change, and waiting code must stay replayable across deploys. |
| A due time on `OutboxDeliveries` | Rejected. The claim blocks a row while an earlier row of the same subscriber and aggregate is unfinished, so a long wait would block later deliveries. |

The [comparison](#comparison-of-existing-products) of ten products is at the end.

## The design

### 1. Planning a run

Inside `Apply`, after the domain method succeeds:

```csharp
await ctx.Schedule(repair, new CloseRepairInput(repair.Id.Value), new()
{
    Purpose = "close-unanswered-repair",
    Due = Due.At(clock.EndOf(clock.Today.AddDays(days.Value)), $"{days.Text} days after the work was done"),
    Why = "Nobody said that the problem is still there",
    Group = RepairSchedules.Closing,
    OnPause = OnPause.MoveDate,             // or OnPause.KeepDate; required
});
await ctx.CancelRuns(repair, "close-unanswered-repair");   // a later action, when the reason is gone
```

- The first argument is the **subject**: the tracked aggregate root that the run is about. The target action may change another record.
- The target action must carry `[Schedulable(version)]`. The registry reports a missing mark.
- **A record has at most one open run per purpose** (my call), enforced by a unique index. Planning the same purpose again moves the open run. That is what a changed deadline needs. A purpose matches `^[a-z0-9-]+$` and is never renamed while runs are open.
- The preview lists the planned or cancelled runs as ordinary changes. Confirming the action therefore confirms the run.
- The input is validated when planned. Invalid input there is a programming error and fails the call. When the run starts, the input is validated again and all business rules and domain checks apply, because months may have passed.
- `CancelRuns` never cancels the run that is currently executing.

**The due time must not make the preview stale.** The token binds every change, and preview and execute run at different moments.

| Form | Use | The preview shows |
|---|---|---|
| `Due.At(instant, rule)` | A fixed moment, such as the end of a day | The moment and the rule |
| `Due.After(period)` | A period from the save | "when saved" and the rule, such as "24 hours after saving" |
| `Due.WhenSaved(instant, rule)` | A moment that the domain calculated from the clock, such as an emergency deadline | "when saved" and the rule |
| `Due.Local(date, time, zone?)` | A time on the wall clock | The moment and the rule |

- The change set hides the moment for that one run, the way `ctx.Withhold` hides values per entity. `[WhenSaved]` on the property would hide every date.
- The event payload is in the token too, so it holds the rule and, only for a fixed moment, the date.
- `Due.At` with a moment taken from the clock is a mistake that a test with a standing clock does not find. The test helpers therefore get an execute that moves the clock between preview and execute, and the `tdd` skill asks for it on each action that plans a run.

**What the preview may reveal.** Whoever runs the planning action sees its preview, also without `schedule.read`: a tenant who reopens a repair sees that the planned closing is cancelled. `Why` and the rule must therefore be fit for every caller of that action. The input is always withheld.

### 2. Data

A run belongs to its subject. There is no `Schedule` aggregate.

- **Its events are raised on the subject**, through an explicit member of `IAggregateRoot` that only the framework calls, like `IncrementVersion`. The history rows then have the subject's type, id, version and access groups. `get_history`, `list_activity`, the change stream and `[ReadPermission]` work without a special case, and a record has one timeline.
- **The subject gets a new `Version`** when a run is planned, cancelled, moved, paused or marked. Two of those at once conflict, and one caller previews again.
- `ScheduledRun` lives beside `OutboxDelivery` in `Data/`, because it points to the history row that planned it. Groups and events are in the Domain.
- `ChangeSetReader.RootOf` finds an owner through foreign keys, which a table for every aggregate type cannot have. It gets one more way: an entity that names its subject's type and id belongs to that tracked root.

`ScheduledRun` columns:

| Group | Columns |
|---|---|
| About | `SubjectType`, `SubjectId`, `Purpose`, `PlannedByHistoryId` |
| What | `Action`, `InputVersion`, `Input` (JSON) |
| Why | `Why`, `DueRule` |
| When | `DueAt` (UTC), optional `LocalTime` and `TimeZone`, `OnPause`, `PausedAt` |
| State | `Planned`, `Paused`, `Done`, `Cancelled`, `NeedsAttention` |
| Bookkeeping | `Group`, `ReadyAt`, `FirstStartedAt`, `Attempts`, `Failures`, `LeaseUntil`, `LastError`, `CompletedAt`, `ExecutionId` |

- `ReadyAt` starts equal to `DueAt` and moves on a retry. `DueAt` stays the date people see.
- **`State` and `Attempts` are concurrency tokens** of the run row. That is what guards a run against a cancel at the same moment; see "Running". `Attempts` counts the claims and also rises with every change to the run, so a worker with an old claim cannot finish a run that was moved meanwhile. `Failures` is what the limit of 10 counts.
- Bookkeeping columns stay out of the preview's change set, as `Version` does today.
- `SchedulePause` marks a paused record, so that a run planned during the pause is paused too. It belongs to the subject like a run.
- `ScheduleGroupState` is a small aggregate of its own, because a stop is about no record. It exists once a group was stopped for the first time and has `[ReadPermission("schedule.read")]`.
- Only the pipeline changes state. A new `ScheduledRunStore` in `Data/` changes bookkeeping and deletes old finished runs. `StateChangeTests` allows it by name, as it does `OutboxStore`.
- The claim uses an index that starts with the group and the state, so finished and paused rows cost nothing.
- Events: `schedule.run_planned`, `run_cancelled`, `run_moved`, `paused`, `resumed`, `run_needs_attention`, `run_retried` on the subject; `schedule_group.stopped` and `released` on the group. None is an `IWebhookEvent`. No payload holds the input or `Why`.
- An action that deletes a record cancels its open runs in the same save. The pipeline does this, so that no run is left without a subject (my call).

### 3. Running

`SchedulerWorker` follows `OutboxWorker`: claim with a lease (`FOR UPDATE SKIP LOCKED` on Postgres), then run. It claims at most one run per record at a time, oldest `ReadyAt` first.

The run goes through `ActionRunner` as the system, carrying its run id and attempt. In `ActionPipeline.ExecuteCoreAsync`, after the change set is hashed, the pipeline loads the run, checks that it is still planned and belongs to this attempt, and marks it done **in the same `SaveChanges`**. Consequences:

- A crash before the save leaves no effect, and the lease expires. A crash after the save leaves a finished run. There is no state in between.
- A cancel, a pause and a run that race cannot all commit: the update of the run row checks `State` and `Attempts`, and the loser gets `preview.stale`. The run does not load or change its subject for this, so running costs no extra conflict.
- Today the pipeline skips the save when an action changes nothing and raises no event. For a run it must save anyway, or an action with nothing to do would run again.
- The system skips access groups and permissions, as every `ActionRunner` call does. The person who planned the run was checked when it was planned.
- Outside effects such as a message go through the outbox as today. That delivery is still at least once, so receivers must be idempotent.

**Cause.** The worker opens the same scope as an outbox delivery, with a new recorded kind `schedule`: the name is the purpose, the reference is the run id, and `CausationId` is the history row that planned the run. `History` gets a column for the due time, as the [causes design](2026-12-20-history-change-causes-design.md) foresaw. `get_history_chain` then shows the planning and the effect together. `Why` is passed as the `reason`, on the history of the subject only: when the action changes another record, that record's readers may not see the subject, so its rows get no reason.

A successful run raises no event of its own. When its action changes another record than the subject, the subject's own history does not show that it ran; the chain and `list_scheduled_runs` do (my call: an event would cost a write to the subject on every run).

### 4. When a run does not succeed

| Outcome | What happens |
|---|---|
| Exception, timeout or lost lease | Retry with the outbox's backoff; after 10 attempts, `NeedsAttention` |
| `preview.stale` from a concurrent write | The same retry. A run that was cancelled, paused or moved meanwhile is left alone |
| `rule.blocked` or a soft rule, with `retryAfter` | Wait until then, without counting an attempt. More than 30 days past `DueAt`: `NeedsAttention` (my call) |
| The same without `retryAfter`, and any other domain or validation error | `NeedsAttention` at once |

- The system never overrides a soft rule, as today.
- `NeedsAttention` is set by the action `flag_scheduled_run`, which the worker calls. It raises an event on the subject, so open pages see it and an app can notify somebody through a handler.
- A person then retries the run, moves it, cancels it, or performs the action themselves with an acknowledgement and cancels the run.

### 5. Pause and resume

- `OnPause.MoveDate`: new date = resume time + the waiting time that was left. Due 20 March, paused 10 March, resumed 30 March gives 9 April. A run that was already overdue becomes due at once.
- `OnPause.KeepDate`: the date stays. If it has passed, the run is due at once, within its group's limit.
- The resume preview names the new dates in its summary, which the token does not bind. In the change set, a moved date follows the clock and is shown as "when saved".

### 6. Groups, limits and emergency stop

- A group is declared in code with a `Setting<int>` for the most starts per hour and, optionally, one per day. No group can therefore start an unlimited burst by accident (my call). As settings, the limits have an owner, a range, history and a start date, and an operator changes them without a deploy.
- The smallest value is 1. Stopping is a separate action, so that it is visible as a stop.
- The limit always applies, so it also spreads the catch-up after downtime. It counts a run's first start, over a rolling window, and holds across instances: claims are serialised per group.
- `stop_schedule_group` prevents new starts; a worker checks it again before each run of a batch it already claimed. A run that is already executing finishes. Dates do not move.
- `release_schedule_group` resumes at the normal limit. Its preview says in the summary how many runs are overdue and about how long they will take. The number changes by itself, so it is not part of the change set.
- Attempts, lease, poll interval, the 30-day wait and the 90-day retention are technical configuration, in the `Scheduler` section.
- **A changed setting does not move runs already planned**, as with deadlines in the example. An app that wants that reacts to the setting's event with a handler that plans again.

### 7. Time

- A stored due time is always an exact instant, in UTC like every stored moment.
- `Due.Local` uses `Settings:TimeZone` unless the call names another zone. A time skipped by daylight saving moves forward by the gap; a time that occurs twice uses the first one (my call). `CalendarDays` already does this for midnight and gets the general form.
- A moved run with a local time goes to the next occurrence of that time, so a 09:00 reminder never becomes one at 03:17.
- **The calendar seam:** an app calculates its own date and passes `Due.At(instant, rule)`, as `WorkingDays` in the housing example already can. When the framework itself moves a date on resume, it asks an optional `IDueDateAdjuster`, where the app can skip a holiday.

### 8. Deploys

- The run stores the action name and input version. `[Schedulable(2)]` with an older stored version needs an upgrade step from version 1 to 2, working on JSON. `FormerNames` covers a renamed action.
- A test compares each schedulable input with a committed snapshot, one file per action. It fails when the input changes without a new version and an upgrade step.
- At startup the app logs an error for every open run it can no longer run, so the problem shows at deploy time and not months later. `list_scheduled_runs` marks them too. When due, they go to `NeedsAttention`; input is never guessed.

### 9. Actions, queries and permissions

| Permission | Operations | Roles (my call) |
|---|---|---|
| `schedule.read` | `list_scheduled_runs`, `list_schedule_groups` | viewer, member, officer, admin |
| `schedule.manage` | `cancel_scheduled_run`, `move_scheduled_run`, `retry_scheduled_run`, `pause_schedule`, `resume_schedule` | member, officer, admin |
| `schedule.control` | `stop_schedule_group`, `release_schedule_group`, `flag_scheduled_run` | admin |

Tenants and contractors get none of them.

- **Changing a run** loads its subject as a tracked record. The pipeline's own check then refuses a record outside the caller's access groups with `auth.record_forbidden`. The actions also ask for the subject type's `[ReadPermission]`, as `get_history` does.
- **Seeing a record is not always managing it.** An officer who lives in another building sees their own repair there. A record type can therefore answer "may this caller manage it" (`IManagesSchedule`, optional); the repair asks whether the caller is an officer of its building.
- **Listing** follows the rule of `list_activity`: the types the caller may read and, for grouped types, the groups on the record's newest history row. Nothing copies the groups. Every subject has such a row, because planning writes one. Each query gets a test with a user outside the group.
- `list_scheduled_runs` is a paged list, nearest date first, with filters for state, group, subject and due (`overdue`, `upcoming`). It shows the date, the rule, the reason and the last error, and never the input. `list_schedule_groups` is bounded by code and returns a plain list.
- Bringing a run forward to now is `move_scheduled_run`. The group limit still applies.

### 10. Example, web app, telemetry

- **Example (my call):** a finished repair whose tenant does not answer closes by itself. `record_work_done` plans `close_repair` after the new setting `repair.auto_close_days` (14 days, 1 to 60, own value per building). At most 200 close per hour, also a setting. `reopen_repair` and `close_repair` cancel it.
  - It needs no new action, and the chain runs from the contractor's visit to the closing.
  - A repair without the investigation it needs, or with a new open work order, breaks an existing hard rule. That shows the `NeedsAttention` path.
  - The setting is internal, not law, and says so. An officer can still close earlier.
- **Demo data:** steps in the past plan runs in the past. The steps leave no such run open, or the worker would start it at once; one future run stays, to have something to show.
- **Web:** a `/schedule` page in the style of the other lists, with a group section for administrators, and a "Planned" panel on the repair page for officers. Changes go through `<PreviewConfirmDialog>`. History entries show the new cause. A retry or a success that changes nothing sends no hint, so those show at the next refetch.
- **Telemetry:** a span per run linked to the trace that planned it; metrics for outcomes, lateness, overdue runs and runs that need attention.
- Finished and cancelled runs are deleted after 90 days (my call). History keeps the events.
- `scripts/remove-example.sh` must also remove the snapshot of `close_repair`. The framework stays, tested on the Notes fixture.

## Build order

Everything this design waited for is merged: auth, access groups, runtime settings and history causes.

1. **Core:** runs that belong to their subject, `ctx.Schedule` and `CancelRuns`, done in the same save, worker, cause, group limits, failure paths, input versions, list, cancel, move, retry, and the example.
2. **Control:** pause and resume, stop and release.
3. **Web app.**

Each part ends green and updates `AGENTS.md`, the roadmap and the skills `add-action`, `change-action-contract`, `add-access-groups`, `add-setting`, `tdd` and `investigate`.

Main files: `Actions/ActionPipeline.cs`, `ActionRunner.cs`, `ActionContext.cs`, `ActionCaller.cs`, `Cause.cs`, `ActionRegistry.cs`, `Actions/Preview/ChangeSetReader.cs`, `Auth/RolePermissions.cs`, `Data/HistoryEntry.cs`; `Domain/Common/IAggregateRoot.cs`, `AggregateRoot.cs` and `CalendarDays.cs`; new `Actions/Scheduling/`, `Data/ScheduledRun.cs`, `Data/ScheduledRunStore.cs`, `Features/Scheduling/`, `Domain/Common/Scheduling/` and `Domain/Scheduling/`. `PreviewToken.cs` does not change. Reuse the claim, lease and settle pattern of `Data/OutboxStore.cs` and `OutboxProcessor.Backoff`.

## Verification

- **Fast suite (SQLite):** the worker is off. A helper `RunScheduledAsync()` runs everything due after `Factory.Time` is advanced. Framework tests use the Note fixture. They cover a failed or stale execute that plans nothing, a clock that moves between preview and execute for each form of `Due`, a run whose action changes nothing, every row of the outcome table, both pause behaviours, limits after a long gap, daylight-saving days, upgraded and unknown inputs, and a run that cancels its siblings. Each new action has `[Covers]` tests.
- **Access:** an outsider cannot list, cancel, move or pause a run of a grouped record, or see it in history or the change stream. After the record moves to another group, the old group cannot either.
- **Postgres suite:** two workers never run one run twice; the group limit holds with two workers; cancel against run has one winner; a worker stopped before the save is recovered; the claim uses its index with 1,000,000 waiting rows, and the list stays usable with them for a user with few groups.
- **By hand:** finish a repair in the running app, set the date to a few minutes ahead, restart the AppHost, and see it close once.
- `scripts/verify.sh` prints `VERIFY OK`.

## Risks

- **Every execute path passes through the changed pipeline.** Keep the run branch small, and test that normal calls behave as before.
- **The actions on runs load "some aggregate root" by type name and id.** No action does that today: each names one aggregate class, which the registry reads. Prove this first. If it does not fit, the fallback is a small extension of the registry, not a separate aggregate.
- **The list's access check is a subquery per row.** `list_activity` lives with it because it reads the newest rows. The Postgres test decides whether it needs another index.
- **A busy record:** two actions that plan for the same record at once conflict, and one caller must preview again.
- **A limit set too low** builds a backlog. The overdue metric and the group list show it.

## Left to the builder

Type and file names within the conventions, poll interval, batch size and parallelism, how claims are serialised per group, how the worker reads a setting outside an action, the shape of the upgrade step, and commit boundaries.

## Comparison of existing products

Versions and licences were checked on 2026-12-19. "Saved with our change" means that planning a job can be part of our own EF Core transaction.

| Product | Licence | Saved with our change | What decided it |
|---|---|---|---|
| [Quartz.NET](https://www.nuget.org/packages/Quartz) 4.10.0 | Apache-2.0 | [Yes](https://www.quartz-scheduler.net/documentation/quartz-4.x/tutorial/job-stores.html) ¹ | At most once, or at least once with recovery ([best practices](https://www.quartz-scheduler.net/documentation/best-practices.html)); a job is marked done apart from our save |
| [Hangfire](https://www.nuget.org/packages/Hangfire.Core) 1.8.25 | LGPL v3 | Not confirmed | A job can run twice; [throttling](https://docs.hangfire.io/en/latest/background-processing/throttling.html) is paid and not for Postgres |
| [TickerQ](https://github.com/Arcenox-co/TickerQ) 11.6.1 | Source-available, paid above $5M revenue | [Yes](https://tickerq.net/docs/entity-framework/transactional-scheduling) | The licence does not suit a public template; at least once |
| [Wolverine](https://www.nuget.org/packages/WolverineFx) 7.2.0 | MIT | Likely ¹ | A [cancel](https://wolverinefx.net/guide/messaging/scheduled-cancellation) applies only after the commit; a second message pipeline beside ours |
| [MassTransit](https://www.nuget.org/packages/MassTransit) 9.3.1 | Commercial | Not documented | The licence |
| [Temporal](https://docs.temporal.io/workflow-execution/limits) 1.33.0 | MIT | No ² | A separate server; waiting code must stay replayable |
| [Dapr jobs](https://docs.dapr.io/developing-applications/building-blocks/jobs/jobs-overview/) 1.19.3 | Apache-2.0 | No ² | Needs a sidecar |
| [Durable Task](https://github.com/microsoft/durabletask-dotnet) 1.28.0 | MIT | No ² | Needs a host; waiting code must stay replayable |
| [Elsa](https://docs.elsaworkflows.io/hosting/distributed-hosting.md) 3.11.1 | MIT | Not documented | A workflow engine; several instances need Quartz clustering |
| [pg_cron](https://github.com/citusdata/pg_cron) 1.6.8 | PostgreSQL | Not applicable | Recurring SQL only |

¹ Read only as a summary of the page. ² Concluded from their separate storage, not stated in their documentation.

A table in Postgres as the job queue is common practice outside .NET: [River](https://riverqueue.com/docs/scheduled-jobs) (MPL-2.0) and [pg-boss](https://pgboss.io/api/jobs) (MIT) work this way.
