# Durable Scheduler 2, Control: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** People and agents can pause and resume what is planned for one record, and an administrator can stop and release a whole group.

**Architecture:** A `SchedulePauses` row marks a paused record and belongs to it like a run. Each run's `OnPause` decides its date on resume. `ScheduleGroupState` is a small aggregate that the claim reads, so a stop holds on every instance at once.

**Tech Stack:** As in part 1. No new package.

**Spec:** `docs/superpowers/specs/2026-12-20-durable-scheduler-design.md`, sections 2, 5, 6, 7 and 9

Needs [part 1](2026-12-28-durable-scheduler-1-core.md) merged. Names used here are defined there.

## Global Constraints

- Those of part 1.
- `OnPause.MoveDate`: new date = resume time + the waiting time that was left; an overdue run is due at once.
- `OnPause.KeepDate`: the date stays; if it has passed, the run is due at once, within the group's limit.
- A moved run with a local time goes to the next occurrence of that time.
- A stop never moves a date and never ends a run that is executing.
- Previews do not go stale because time passed: moving dates are shown as "when saved" and named in the summary.

## Review Focus

1. A run is planned while its record is paused: it must be paused too, and get its full waiting time on resume (task 1).
2. Pause, resume and pause again: the time left must not be counted twice (task 1).
3. A pause while the run is executing: either the run finishes or it is paused, never both (task 1).
4. A run that needs attention on a paused record: it stays as it is, and a retry leaves it paused (task 1).
5. A stop while thousands are overdue, then a release: the limit still holds (task 3).

---

### Task 1: Pause and resume one record

**Files:**
- Create: `src/AppTemplate.Api/Data/SchedulePause.cs`, `SchedulePauseConfiguration.cs`; `Features/Scheduling/PauseSchedule.cs`, `ResumeSchedule.cs`; migration `AddSchedulePauses`
- Modify: `Data/ScheduledRun.cs`, `Actions/Scheduling/RunPlanner.cs`, `ScheduleEvents.cs`, `Features/Scheduling/ScheduledRunDtos.cs`, `ListScheduledRuns.cs`
- Test: `Scheduling/PauseTests.cs`, `Features/Scheduling/PauseScheduleTests.cs`, `ResumeScheduleTests.cs`

**Interfaces — produces:**

```csharp
public sealed class SchedulePause : IOwnedBySubject { /* key (SubjectType, SubjectId); [WhenSaved] DateTimeOffset PausedAt */ }
// RunState gains Paused, which counts as open for OpenKey
// ScheduledRun
[WhenSaved] public DateTimeOffset? PausedAt { get; }
public void Pause(DateTimeOffset now);
public void Resume(DateTimeOffset now, Func<ScheduledRun, DateTimeOffset, DateTimeOffset> adjust);
```

| Action (permission `schedule.manage`) | Input | Event on the subject |
|---|---|---|
| `pause_schedule` | `subjectType`, `subjectId` | `schedule.paused` (`Runs`: number) |
| `resume_schedule` | the same | `schedule.resumed` (`Runs`: number) |

The query `get_schedule_status(subjectType, subjectId)`, permission `schedule.read`, returns `pausedAt` and `canManage`: a paused record without runs has no other way to say so.

Both change nothing when the record already is in that state. A record without any run can be paused: that is what covers runs planned later. Errors: `schedule.subject_not_found` (404), the unknown-type error of `get_history`, `auth.forbidden`, `auth.record_forbidden`.

- [ ] **Step 1: Write the failing tests** in `PauseTests`:

| Test | Asserts |
|---|---|
| `Resume_MoveDate_KeepsTheTimeLeft` | due 20 March, paused 10 March, resumed 30 March: 9 April |
| `Resume_KeepDate_KeepsTheDate` | and one in the past is due at once |
| `Resume_OverdueWhenPaused_IsDueAtOnce` | both kinds |
| `Pause_ThenDue_DoesNotRun` | `RunScheduledAsync()` is 0 |
| `Plan_WhilePaused_IsPausedAndGetsItsFullWait` | due in 10 days, planned on day 5 of a pause, resumed on day 8: due 10 days after the resume |
| `PauseTwice_CountsEachPauseOnce` | waits 10, 4 used, pause, resume, 3 used, pause, resume: 3 left |
| `Pause_DuringTheRun_HasOneOutcome` | `BeforeNextSave` pauses: no effect, `Paused` |
| `Retry_OnAPausedRecord_IsPaused` | and the run that needed attention was untouched by the pause |
| `Move_WhilePaused_StaysPausedWithTheNewDate` | through `move_scheduled_run` |
| `Cancel_WhilePaused_Cancels` | through `cancel_scheduled_run`, without a resume |
| `ExecuteLater_Pause_Succeeds` | with a run, the clock 1 s further |
| `ExecuteLater_Resume_Succeeds` | the preview's summary names the new dates; `dueAt` is `when saved` |

- [ ] **Step 2: Run them.** Filter `~PauseTests|~PauseScheduleTests|~ResumeScheduleTests`. Expected: does not compile.
- [ ] **Step 3: Implement.** `PausedAt` of a run is the later of the pause and its own planning, so the time left is `DueAt - PausedAt`. `RunPlanner` reads the marker of the subject. A person who moves a paused run sets its date and `PausedAt` to now, and it stays paused. `move_scheduled_run` and `cancel_scheduled_run` therefore also allow `Paused`.
- [ ] **Step 4: Run them and add the action tests with `[Covers]`.** Expected: pass, architecture tests included.
- [ ] **Step 5: Commit** `feat(scheduler): pause and resume what is planned for a record`.

---

### Task 2: Dates that respect the clock and the calendar

**Files:** Create `Actions/Scheduling/IDueDateAdjuster.cs`, `DueDates.cs`. Modify `Data/ScheduledRun.cs`, `ResumeSchedule.cs`. Test: `Scheduling/DueDatesTests.cs`.

**Interfaces — produces:**

```csharp
/// Optional; the app registers at most one. Returns a moment that is not before the given one.
public interface IDueDateAdjuster { DateTimeOffset Adjust(string purpose, DateTimeOffset due, TimeZoneInfo zone); }

internal static class DueDates
{
    // The next occurrence of time in zone at or after moment.
    public static DateTimeOffset NextAt(DateTimeOffset moment, TimeOnly time, TimeZoneInfo zone);
}
```

- [ ] **Step 1: Write the failing tests.** `NextAt_ReminderAtNine_StaysAtNine`: 03:17 on 5 April becomes 09:00 on 5 April in Europe/London (08:00 UTC). `NextAt_ExactlyAtTheTime_Stays`. `NextAt_OverTheSpringChange_KeepsTheWallClock`. `Resume_WithAdjuster_SkipsAHoliday`. `Resume_AdjusterReturnsAnEarlierMoment_Throws`. `Resume_OverdueRun_IsNotAdjusted`: it is due at once.
- [ ] **Step 2: Run them.** Filter `~DueDatesTests`. Expected: does not compile.
- [ ] **Step 3: Implement.** Order on resume: time left, local time, adjuster.
- [ ] **Step 4: Run them.** Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): keep the wall clock and the calendar when a date moves`.

---

### Task 3: Stop and release a group

**Files:**
- Create: `src/AppTemplate.Domain/Scheduling/ScheduleGroupState.cs`, `ScheduleGroupStateId.cs`, `ScheduleGroupEvents.cs`; `Data/ScheduleGroupStateConfiguration.cs`; `Features/Scheduling/StopScheduleGroup.cs`, `ReleaseScheduleGroup.cs`, `ListScheduleGroups.cs`, `ScheduleGroupRecordNames.cs`; migration `AddScheduleGroupStates`
- Modify: `Data/ScheduledRunStore.cs` (the claim)
- Test: `Scheduling/GroupStopTests.cs` and one class per action and query

**Interfaces — produces:** `ScheduleGroupState : AggregateRoot<ScheduleGroupStateId>`, `[ReadPermission("schedule.read")]`, with a unique `Name`, `Stopped` and `[WhenSaved] StoppedAt`; `Stop(now)` and `Release()`; events `schedule_group.stopped` and `schedule_group.released` (`Name`).

| Operation | Permission | Input and answer |
|---|---|---|
| `stop_schedule_group`, destructive | `schedule.control` | `group`; creates the state on the first stop |
| `release_schedule_group` | `schedule.control` | `group`; the summary says how many are overdue and about how long they take at the limit |
| `list_schedule_groups` | `schedule.read` | plain list: name, label, stopped, since, per hour and per day (each with its value and the name of its setting), starts in the last hour, planned, overdue, needs attention |

Stopping a stopped group changes nothing. An undeclared group gives `schedule.group_not_found` (404). The counts of `list_schedule_groups` cover every record, also those the caller may not see, because an operator needs the real backlog; they name no record.

- [ ] **Step 1: Write the failing tests** in `GroupStopTests`: `Stop_NothingStarts_AndDatesStay`; `Stop_OtherGroupsGoOn`; `Release_ManyOverdue_KeepsTheLimit` (limit 5, 12 overdue: 5, 5, 2); `Stop_RunAlreadyExecuting_Finishes`; `Stop_AfterTheClaim_LeavesTheRestOfTheBatch`; `ExecuteLater_ReleaseWithMoreOverdue_Succeeds` (the number is in the summary only). Postgres, in `ScheduledRunClaimTests`: `Stop_Committed_NoWorkerClaimsAfterwards`.
- [ ] **Step 2: Run them.** Filter `~GroupStopTests`. Expected: does not compile.
- [ ] **Step 3: Implement.** The claim reads the state inside its transaction, after the lock. Renewing a lease before a run reads it again, so a stop also reaches the runs of a batch that have not started. Two first stops at the same moment hit the unique index, and the pipeline answers `preview.stale`.
- [ ] **Step 4: Run them, add the `[Covers]` tests, and regenerate the OpenAPI document and client.** Expected: pass.
- [ ] **Step 5: Commit** `feat(scheduler): stop and release a group`.

---

### Task 4: Documentation and final check

- [ ] **Step 1: Document** pause, stop and the date rules in `AGENTS.md`, "Scheduled runs", and add to `skill:add-action` how to choose `MoveDate` or `KeepDate`: a period the person should have in full moves, a date that others agreed on stays.
- [ ] **Step 2: Try it.** In the running app, stop the group of the example, move a run to now, see that it waits, release it and see it run.
- [ ] **Step 3: Run `scripts/verify.sh`**, and the removal script in a separate worktree followed by `scripts/verify.sh`. Expected: `VERIFY OK` twice.
- [ ] **Step 4: Commit** `docs(scheduler): describe pause and stop`.
