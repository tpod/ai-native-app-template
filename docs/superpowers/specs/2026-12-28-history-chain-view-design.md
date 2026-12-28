# History chain view: design

Date: 2026-12-28. Status: **approved by the project owner on 2026-12-28**, and built. Plan: [history chain view](../plans/2026-12-28-history-chain-view.md).

## Context

One action can set off others: a handler answers its event, or a run it planned starts two weeks later. `get_history_chain` returns all of them as a flat list, and the web app indents that list. It answers "what happened", with three gaps:

- **It does not say whether the chain is over.** A handler may still be working, or a run may be planned for next month. Neither is shown.
- **It hides time.** Two changes one second apart look the same as two changes 14 days apart. With the scheduler, chains last weeks.
- **It repeats itself.** An execute that raises three events gives three entries, and entries are titled by their event, so a list can read "Deadline changed" four times.

In the housing example, real chains are short and long-lasting. A contractor finishes a job, the repair's work is done a second later, and the repair closes by itself 14 days after that. The widest is a repair whose deadline moves for each of its open jobs.

**Decided by the user (2026-12-27 and 2026-12-28)**

1. The chain is drawn as a tree of causes, not as a list or a timeline.
2. It follows changes live. There is no replay and no focus mode.
3. It takes over what a good process view does: say where things stand first, then what comes next, and why.
4. It shows real scenarios: short chains with long waits.

Everything marked **(my call)** was proposed by the author.

## Goals

- The first thing a person reads is the state: working, waiting until a date, paused, needs attention or finished.
- What has not happened yet is part of the picture: handlers that have not run, and planned runs, each at the change that caused it.
- Each change reads as one row, named by its record.
- A person and an agent get the same facts from one query.
- It fits the history panel as it is today, and a phone.

## Non-goals

- The journey of one record through many chains. That is a separate, later feature, and this tree should be usable inside it.
- Possible outcomes, chances or costs. A chain has no plan to compare with, and costs belong to an app.
- Buttons that retry, move or cancel a planned run. The record's page and `/schedule` have them.
- Publishers and webhooks as follow-ups. They change nothing in this app; `list_outbox_deliveries` shows them.
- "Show chain" on the Activity page.
- How often a handler was tried before it succeeded. Finished deliveries are deleted after 7 days, so the answer would depend on the age of the chain.

## Anti-goals

- "Finished" on a chain that is not finished.
- A step or a record that reaches somebody who may not see it.
- Rules about the chain that exist only in the page, so that an agent has to rebuild them.

## Approaches

| Approach | Trade-off |
|---|---|
| **The query returns changes, open steps and a state** (chosen) | One request, one truth for page and agent, and access is checked in one place. It breaks the output of `get_history_chain`. |
| The page combines three queries (`get_history_chain`, `list_scheduled_runs`, `list_outbox_deliveries`) | No contract change. The state would exist only in the page, the outbox part needs a permission that only administrators have, and neither list can be filtered by chain. |
| A second query, `get_chain_status` | No contract change. Two answers from different moments can contradict each other, and an agent must know to ask twice. |

For the drawing, three were compared in mockups: the tree, a lane per record, and a graph. Lanes and graphs need width that the panel does not have. No new package is needed: the lines are borders.

## What people see

A chain that waits, opened from the repair's history:

```
● Waiting until Jan 12, 2027
  Then: close the repair.
  2 changes on 2 records so far

(o) Kestrel Heating, Flat 1  Job
 |  Completed
 |  gita · Web or API · 5 days ago
(*) Gas, Flat 1  Repair
 ¦  Work order ended, Work done, Deadline changed
 ¦  The system · 1 second later
 ¦  You opened this
 •  Now, 9 days to go
( ) Gas, Flat 1  Repair                              [Planned]
    Close the repair
    Jan 12, 2027, 12:00 AM · 14 days after the work was done
```

A change with several follow-ups:

```
(o) Damp and mould, Flat 3  Repair
 |  Assessed, Deadline changed
 |-(*) Harbour Property Services, Flat 3  Job
 |     Deadline changed
 '-( ) Work orders follow repair                     [Trying again]
       Next try: 2:05 PM
```

### The state

| State | When | Title | Line below |
|---|---|---|---|
| `needs_attention` | A run needs attention, or a handler gave up | Needs attention | "Close the repair" did not run. A person has to decide. / A follow-up failed and is not tried again. |
| `working` | A handler has not finished, or is tried again | Working | 1 follow-up has not run yet. / 1 follow-up is tried again at 2:05 PM. |
| `waiting` | A run is planned | Waiting until *date* | Then: close the repair. |
| `paused` | Every open run is paused | Paused | Nothing starts until the record is resumed. |
| `finished` | None of these | Finished | Nothing more will follow. / The planned step was called off. / The planned step continues in another chain. |

- The first that applies wins, from the top.
- A handler that gave up keeps the chain at "Needs attention" for good, because nothing in the app can run it again. That is true to the facts: something that should have followed did not.
- A planned run whose date has passed reads "Overdue" and "Starts soon", as on the record's page.
- The counts below it say how many changes on how many records, over what time, and how many changes the reader can't see.
- The box is a live region (`role="status"`), so a screen reader hears a change of state.

### The rows

- **One row per change**, which is one execute. Its events are one line: "Work order ended, Work done, Deadline changed". "Run planned" is left out of that line when there are other events, because the run has its own row (my call).
- **The record's name comes first**, then the event. A change to several records names each on its own line with its own events.
- **Who** as today: the person with the channel, or "The system".
- **Time** (my call): a person's change says when it was. A follow-up says how long after its cause it came. From one hour on, that becomes a line of its own between the two: "14 days later". A planned run in the future gets "Now, 9 days to go" there.
- **A press opens the row** with what a history entry shows today: cause, reason, settings used, overridden rules, technical details, and for a run its date, the rule of the date and why it is planned.
- **"You opened this"** marks the change whose "Show chain" was pressed. It has a highlighted background and is scrolled into view when the panel opens.
- **Hidden changes** read "A change you don't have access to", with their time.

### The lines

- **A single follow-up goes straight down.** Only a change with several follow-ups makes branches. A chain of ten in a row therefore needs no width.
- What has not happened has a dashed line and a dashed circle, plus a badge in words. Nothing relies on colour alone.
- After three branches inside each other the indent stops, as it does today. Those rows say "Set off by" and the record (my call).
- **Many branches** (my call): a change with more than eight follow-ups shows the first five and "Show 14 more". Follow-ups that lead to the opened change, or that hold an open step, always show. Nothing else folds.

### Endings that are not a change

| What happened | The row | Badge |
|---|---|---|
| The run was called off | ~~Close the repair~~, "Called off by tom", when, and a button "Show that chain" | Called off |
| A person moved it, so it continues in their chain | Close the repair, "Moved by priya", when, and "Show that chain" | Moved |
| It ran and changed nothing | Close the repair, "Nothing had to change" | Done |
| It needs attention | The entry "Run needs attention" and its run are one row: Close the repair, the error's text, and "See the rules" for a business rule | Needs attention |

"Show that chain" replaces the chain in the panel. Back returns one step at a time, and then to the history (my call).

### Where it opens

"Show chain" appears on a history entry when its chain holds other changes, **or when a run is still planned in it** (my call). Without the second part, a change whose only follow-up is due next week would offer nothing. The panel keeps its title and width.

## The query

`get_history_chain` keeps its name, input and permission (`history.read`). Its output becomes an object. This is a **breaking contract change**. The query is days old and the template has no known outside users of it, so it is replaced and not kept beside a new one (my call).

```
ChainDto
  status: ChainStatusDto?        null when the caller may see nothing of the chain
  changes: ChainChangeDto[]      a page, oldest first

ChainStatusDto
  state                          needs_attention | working | waiting | paused | finished
  openSteps                      steps that are working, retrying, planned, paused or need attention
  nextAction, nextAt             the open step that comes first, when the caller may see it
  changes, hiddenChanges, records
  startedAt, lastChangeAt

ChainChangeDto                   one execute
  id                             its lowest entry id; pass the last one as afterId
  executionId
  causedBy                       the executionId of the change that led to it
  occurredAt
  hidden                         true when the caller may see none of its entries
  hiddenEntries                  how many of its entries the caller may not see
  entries: { aggregateType, aggregateId, recordName, change: HistoryEntryDto }[]
  steps: ChainStepDto[]          what it set off that is not a change

ChainStepDto
  kind                           handler | run
  state                          working | retrying | gave_up
                                 planned | paused | needs_attention | called_off | moved | done
  hidden                         true when the caller may not see the change; only kind and state are given
  name                           the subscriber, or the run's purpose
  action, runId, dueAt, dueRule  for a run
  nextAttemptAt                  when it is tried again
  why, errorCode, error
  endedBy: { correlationId, executionId, occurredAt, userId, userName }?   for called_off and moved
```

- `limit` counts changes, no longer entries: 50 by default, at most 200.
- `status` covers the whole chain, on every page.
- `get_history` gets `chainUnfinished`, beside `chainChanges`: how many runs of the chain are still open, and how many of its handlers have not finished or gave up.

### Where the steps come from

- **Handlers**: `OutboxDeliveries` of the chain's entries whose subscriber is a handler and whose status is not `done`. In flight, or pending without a failed attempt: `working`. Pending after one: `retrying`. Dead: `gave_up`.
- **Runs**: each `schedule.run_planned` and `schedule.run_moved` entry of the chain names its run.
  - The run belongs to this chain while `PlannedByHistoryId` is that entry. Its row gives the state and the date, also after a pause moved the date.
  - When a later entry of the record moved or cancelled the run, the step is `moved` or `called_off`, and `endedBy` is that entry. This comes from history alone, so it still works after the run's row is deleted (90 days).
  - A run that made a change is no step: the change is there, with cause `schedule`. A run that is done without one is `done`, until its row is deleted.
- **Its place** is the newest change in this chain that is about the run: the one that says it needs attention, otherwise the one that planned it.

### Who may see what

- A step is shown to whoever may see the change it hangs on. Otherwise it is `hidden`, like the change. It still counts in the state, or the state would be wrong.
- A run's action, purpose, date, rule and error code are already in the record's history, so they need no more than that.
- `why` and a run's `error` need `schedule.read`. A handler's `error` needs `outbox.read`. The scheduler keeps both out of history on purpose. Without the permission they are null.

## Live

- Every change already refetches an open chain (`showsAll`). A run that is planned, moved, paused, flagged or cancelled raises an event, so it does too.
- **A handler that finishes without changing anything raises nothing**, and the page would say "Working" for ever. So while a handler step is `working` or `retrying`, the chain is read again: at its next try, but at least 2 and at most 60 seconds apart (my call). `AGENTS.md` forbids a refetch interval for data that raises events; deliveries raise none. It stops when the page is in the background. A run that had nothing to change, or that failed and is tried again, raises nothing either, so the chain is also read again 10 seconds after a run starts, and every 30 seconds while it is late.
- New rows fade in within 180 ms. With reduced motion they just appear.

## Accessibility

- Nested ordered lists, not an ARIA tree (my call). A tree may not hold the buttons and links that an open row has. The nesting says what led to what, also where the page draws a straight line.
- Each row is a button with `aria-expanded`, reached with Tab.
- Checked with `expectAccessible` in light and dark, and at 375 px without sideways scrolling.

## Tests

- **Api**, with the Note fixtures only: a change with several events is one change; paging by change; `causedBy` when the cause is not the first entry of its execute; each step state; each chain state and which wins; a paused run whose date moved; a run moved or cancelled from another chain, also after its row is deleted; a hidden change with an open run; `why` and `error` without the permission; a chain the caller may see nothing of; `chainUnfinished`.
- **Browser** (`history.spec.ts`), with neutral records: each state; straight and branched; many follow-ups; "Show that chain" and Back; a chain that grows while it is open; the repeated read starts and stops; keyboard; both themes; 375 px. An unexpected request fails a test there, which proves that the page shows nothing an agent cannot get from the same query.
- **Housing**: the test `WorkDone_ContractorCompletes_ChainReachesTheClosing` also checks the chain while it waits.
- `scripts/remove-example.sh` still leaves a green repository: no framework file may depend on the housing example.

## Documentation

`AGENTS.md` ("Why each change happened"), the MCP server instructions and the query's description say what the state and the steps mean. `src/web/openapi.json` and the client are generated.

## Left to the builder

- How the tables are read, as long as the number of queries does not grow with the length of the chain. Every column to look up already has an index (`CorrelationId`, `ExecutionId`, `HistoryEntryId`, `PlannedByHistoryId`), so no migration is expected.
- How the web components are split. The tree takes the query's answer and the opened entry, and knows nothing of the panel, so that another page can use it.
- Exact spacing and icons, within the shadcn/ui components and Tailwind tokens the app has.
