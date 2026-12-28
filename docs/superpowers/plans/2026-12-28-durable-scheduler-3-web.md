# Durable Scheduler 3, Web: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** People see what is planned, why and when, and can cancel, move, retry, pause and resume it; administrators can stop and release a group.

**Architecture:** One page `/schedule` built from the existing list parts, and one reusable panel `<PlannedRuns>` that a record's page places. Everything reads the generated client, and every change goes through `<PreviewConfirmDialog>` or `<FormDialog>`.

**Tech Stack:** React, TypeScript, TanStack Query, shadcn/ui, Tailwind tokens, Playwright with a mocked Api. No new package.

**Spec:** `docs/superpowers/specs/2026-12-20-durable-scheduler-design.md`, section 10

Needs [part 2](2026-12-28-durable-scheduler-2-control.md) merged. Follow `skill:frontend-feature`.

## Global Constraints

- Never edit `src/web/src/components/ui/*` or `schema.d.ts`. Tailwind tokens only.
- Moments are shown in the app's time zone (`lib/app-time.ts`), never the browser's.
- Filters live in the URL. A button that repeats per row has an `aria-label` that names its row.
- A user without `schedule.read` sees neither the page, the menu item nor the panel; without `schedule.control`, not the buttons of a group. A run's menu follows its `canManage`, and Pause and Resume follow `canManage` of `get_schedule_status`: `schedule.manage` alone does not mean every record.
- The page, the panel and the group section stay after `scripts/remove-example.sh`. Only their place on the repair page belongs to the example.
- Words, not codes: "Needs attention", never `needs_attention`.

## Review Focus

1. A run becomes due while the page is open: it shows as overdue without a reload (task 1).
2. A run of a subject type that has no page and no name: a readable row without a broken link (task 1).
3. A long `Why` or last error on a phone: no sideways scrolling (task 1).
4. The run finishes while its cancel dialog is open: the dialog explains it and offers a new preview (task 2).
5. A record with nothing planned: the panel says so and still offers a pause (task 2).

---

### Task 1: The page `/schedule`

**Files:**
- Create: `src/web/src/pages/schedule-page.tsx`, `src/web/src/lib/schedule-items.tsx`, `src/web/src/lib/schedule-labels.ts`, `src/web/e2e/schedule.spec.ts`
- Modify: the routes and the menu (`lib/nav.ts`), `api/queries.ts`, `lib/records.ts` (which page shows a record type), `e2e/fixtures.ts`, `e2e/accessibility.spec.ts`
- Test: `lib/schedule-labels.test.ts`, `lib/nav.test.ts`

**Interfaces — produces:** `stateLabel(run)`, `dueText(run, now)`, `useScheduledRunItems()` in the shape of `use…Items` in `lib/repair-items.tsx`; queries `scheduledRuns(input)` and `scheduleGroups()`.

Each row shows the record with a link to it, what will happen, the date with its rule, `Why` and the state. "Needs attention" also shows the last error. Filters: state, due, group. Without a filter the page shows open runs.

- [ ] **Step 1: Write the failing tests.** Unit: `stateLabel` for each state, and "Overdue" for a planned run past its date; `dueText` with and without a rule. Browser: `lists open runs, nearest first`; `filters live in the URL`; `a run becomes overdue while the page is open` (Playwright's clock); `a record without a page has no link`; `a viewer sees no buttons`; `long texts wrap at 375 px`; the page in both themes in `accessibility.spec.ts`.
- [ ] **Step 2: Run them.** From `src/web`, the unit and browser test scripts of `package.json`. Expected: fail.
- [ ] **Step 3: Implement** with `<PagedListView>`, `<StatusBadge>`, `usePassed` for overdue and `usePageTitle("Schedule")`. A hint for a record refetches the runs: check how `lib/live-updates.ts` maps types to queries and add `list_scheduled_runs` for every type.
- [ ] **Step 4: Run them.** Expected: pass.
- [ ] **Step 5: Commit** `feat(web): add the schedule page`.

---

### Task 2: Change a run, and the panel on a record

**Files:**
- Create: `src/web/src/components/planned-runs.tsx`, `src/web/src/components/move-run.tsx`
- Modify: `lib/schedule-items.tsx`, `lib/change-labels.ts`, `components/history-entry.tsx` (`causeText`), `pages/repair-detail-page.tsx`
- Test: `e2e/schedule.spec.ts`, `e2e/history.spec.ts`, `e2e/record-pages.spec.ts`

**Interfaces — produces:** `<PlannedRuns subjectType subjectId />`: the record's open runs with their menu, and Pause or Resume. `<MoveRun run />`: a `<FormDialog>` with `<DateTimeField>`, and "Run as soon as possible" which sends no date.

The menu per run: Move, Cancel, and Retry only for "Needs attention". A run that needs attention also links to the rules page when its `lastErrorCode` is `rule.blocked`.

- [ ] **Step 1: Write the failing tests.** `cancel previews, confirms and removes the row`; `move sends the date in UTC for the app's time zone`; `run as soon as possible sends no date`; `retry shows only where it works`; `a run that finished meanwhile explains itself` (`schedule.run_state`, then a new preview); `the panel says that nothing is planned and offers a pause`; `a paused record without runs still offers Resume after a reload`; `a run that the user may not manage has no menu`; `resume shows the new dates`; `a tenant's repair page has no panel`; history: `a planned change shows "Planned: …" with its due time`.
- [ ] **Step 2: Run them.** Expected: fail.
- [ ] **Step 3: Implement.** `causeText` for `schedule`: "Planned: {the purpose in words}, due {time}". The preview shows the summary of `resume_schedule`, because only it has the dates.
- [ ] **Step 4: Run them.** Expected: pass.
- [ ] **Step 5: Commit** `feat(web): show and change what is planned for a record`.

---

### Task 3: Groups

**Files:** Create `src/web/src/components/schedule-groups.tsx`. Modify `pages/schedule-page.tsx`. Test: `e2e/schedule.spec.ts`.

A section above the list: per group its label, starts in the last hour of the limit, overdue, needs attention, and "Stopped since …". The limit links to its setting. With `schedule.control`: Stop, or Release.

- [ ] **Step 1: Write the failing tests.** `stop asks first and then shows Stopped`; `release shows how many wait and how long it takes`; `a stopped group is visible without schedule.control, without a button`; `no group at all hides the section`.
- [ ] **Step 2: Run them.** Expected: fail.
- [ ] **Step 3: Implement.** Stop uses the destructive button. The number of overdue runs changes by the clock alone, so refetch the groups every minute while the page is visible.
- [ ] **Step 4: Run them.** Expected: pass.
- [ ] **Step 5: Commit** `feat(web): stop and release schedule groups`.

---

### Task 4: Documentation and final check

- [ ] **Step 1: Document.** `skill:frontend-feature` says where `<PlannedRuns>` goes. In `README.md` tick or remove "Durable scheduler" as the list does for finished items; in `docs/roadmap.md` delete its row, set the spec's status to built, and keep the note on recurring jobs with the open question where a cause chain ends.
- [ ] **Step 2: Try it** in the running app with the demo data, as `helen`, `priya` and `tom`, in both themes and at phone width.
- [ ] **Step 3: Run `scripts/verify.sh`**, and the removal script in a separate worktree followed by `scripts/verify.sh`. Expected: `VERIFY OK` twice.
- [ ] **Step 4: Commit** `docs(scheduler): the scheduler is built`.
