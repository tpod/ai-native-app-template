# Client cache and prefetch: design

Date: 2026-12-21. Status: approved and built on 2026-12-22. The section "Paged lists" is replaced by `2026-12-21-server-side-lists-design.md`, except for `get_projects`.

This replaces the section "Phase 2: in-memory cache" of `2026-12-18-live-updates-design.md`. Phase 1 of that document, the change stream, is implemented and is the base for this one.

Items marked **(user)** were decided by the user. Items marked **(my call)** were settled by the author and are open to correction. **(changed)** marks a my-call that differs from the earlier phase 2 text.

## Intent

The UI and navigation feel near instant, because most of what a user opens is already in the browser when they open it **(user)**. The cache exists for speed. It is not for working without a connection **(user)**.

## Goals

- Opening a record that was prefetched or recently viewed shows its content at once, without "Loading…".
- A change by anyone refetches only the data it affects, instead of every query on screen.
- One prefetch strategy that every page and aggregate can use, set per list **(user)**.
- A new aggregate gets the useful default without extra server code.

## Non-goals

- Storing anything on disk. That is phase 3, see "Later".
- Showing data without a connection **(user)**.
- Filtering, sorting or searching records locally. The server answers those.
- Optimistic updates. Every write still needs preview, confirm and execute.
- Telling a prefetch from a real view on the server. The app keeps no log of who read what.

## Anti-goals

- **Old data shown as current with no end.** Every cached item gets old by itself, also when a hint was missed.
- **Prefetching that slows down what the user asked for.** It uses few connections and never delays a click.
- **A second way to read data.** Prefetched data comes from the same queries, with the same access checks.
- **Prefetched previews.** Preview tokens expire and work once.

## Approaches considered

**A. Extend the TanStack Query cache.** Chosen **(user)**. Pages keep `useQuery`; small modules around the cache decide what to prefetch and what to refresh. Cost: we own that code, and in phase 3 the disk code.

**B. As A, with TanStack's per-query persister for the disk part.** It is experimental, does not save data written directly into the cache, and expires by fetch time instead of last view. This only matters in phase 3.

**C. TanStack DB.** Stores each record once and filters locally. Cost: every page is rewritten on a release candidate, large lists still need the server, and our list rows and details have different shapes. It is the better choice for an app that needs instant search and sorting over thousands of records.

## Overview

```
 change stream ──> freshness ──> TanStack Query cache <── prefetch
                       ^                  │
 own execute ──────────┘                  └──> pages
```

- **Query definitions** say what can be cached, under which key and which aggregate types it depends on.
- **Freshness** applies changes to the cache: what becomes stale and what is refetched now.
- **Prefetch** loads data before the user asks for it.

The logic is in plain modules without React, so that Vitest can test it as it tests `refetch.ts` today.

## Query definitions

Every cached query is defined once in `src/web/src/api/queries.ts`. Pages use the definitions and never write a key by hand.

| Kind | Key |
|---|---|
| List | `['Project', 'list', 'list_projects', input]` |
| Record | `['Project', 'item', id, 'get_project']` |
| Other data of a record | `['Project', 'item', id, 'get_history']` |
| Data of no aggregate, such as `list_rules` | `['app', 'list_rules', input]` |

- The key starts with the aggregate type as it appears in a hint.
- A query that shows data of other types too names them, for example a list of projects with their owner's name. A change to any of those types makes it stale. **A type that is not named here is the one way to show old data,** so the skill says this at the step where a query is defined.
- `['session']` and previews keep their keys and are not part of this.
- Data of no aggregate has no hints, so it counts as stale at once: it is shown from the cache and refetched when opened.

### Errors

Query functions throw a `ProblemError` instead of returning `{ problem }`. Otherwise a temporary error would be cached as fresh data. **(my call)**

- One component shows both kinds of error: a problem from the server, and no answer at all.
- A problem with a status below 500 is not retried.
- When a refetch answers 403 or 404, the old data leaves the cache and the page shows the problem.
- After any other failed refetch the page keeps its data and shows the error above it, as today. A form someone is typing in must not disappear.
- A failed prefetch is silent. Opening the record loads it normally.

## Freshness

### Applying a change

A hint names `type`, `id` and `version`. It makes stale:

1. every query of that record;
2. every list of that type, because any change can alter which rows it has and their order;
3. every query that names the type as an extra dependency.

What happens then depends on where the data is:

| Data | Refetched |
|---|---|
| On screen | After a random delay of up to 500 ms, as today |
| Recently viewed | In the background, see below |
| Anything else in the cache | When opened. The cached version shows meanwhile |

A request that was already running when the hint came is followed by another one and is not cancelled, as `refetchData` does today. **(changed)** The earlier text said to cancel it, but then a slow page never loads while changes keep coming.

### Own changes

`ExecuteResponse` gains `aggregates: [{ type, id, version }]`, with every aggregate root the execute changed. This is an additive contract change on HTTP and MCP. `PreviewConfirmDialog` applies them like hints, without the delay, instead of refetching everything.

The browser remembers the highest version it has applied per record and skips a hint that is not newer. This skips the echo of its own change and the hints that the stream repeats after a reconnect. A `reset` clears that memory.

### Recently viewed

The browser keeps what the user opened last fresh in the background **(user)**:

| Kind | Limit, across all types |
|---|---|
| Records | Last 20 opened **(my call)** |
| Lists, each with its own filter, sort order and page | Last 5 opened **(my call)** |

- The limits are global and not per type **(user)**. They follow what the person works on now.
- Lists have their own limit because they become stale much more often, and so that opening 20 records does not push out the lists.
- Only what the user opened counts, not what was prefetched. A record's history does not count.
- Each one refetches at most once per 5 seconds and only while the tab is visible. A hidden tab catches up when it is shown again. **(my call)**

### How long data stays

- **Fresh** for 10 minutes while the stream is connected, unless a hint makes it stale. **(changed)** The earlier text said forever. The limit costs an unnoticed background refetch, and it ends the effect of a hint that never came: a commit slower than `LateCommitWindow`, or a dependency someone forgot to name. Data that stays on screen is read again after that time, because being stale alone does not refetch it.
- **Stale at once** when the stream has been disconnected for 10 seconds.
- **Dropped** 4 hours after it was last on screen or fetched, also when it was recently viewed. **(changed)** The earlier text said 30 minutes, which a lunch break exceeds.

These numbers and those above are constants in one file.

### First connection and reset

- On the first `hello`, every query that started before it is made stale, as today: a change could have come between its read and the start of the stream.
- `reset` works as today: everything is stale, and `clear: true` also drops what is not on screen.

### Session

Two things that today follow from refetching everything need code of their own:

- A change to the `User` with the caller's own id, and every `reset`, refetches the session.
- Cached pages send no requests, so an active user could look idle and be signed out. On navigation the session is refetched when the last request that counted as use is more than 5 minutes old.

## Prefetch

### Always

These apply to every list whose rows have a detail page **(user)**:

| Trigger | Loads |
|---|---|
| The mouse rests on a row for 80 ms | That record |
| Keyboard focus, touch or a click anywhere in a row, such as opening its menu | That record, at once |
| The list has 5 rows or fewer in total | All of them. A search field is debounced first |

And for any paged data, on list pages and inside detail pages **(user)**:

| Trigger | Loads |
|---|---|
| A page of a paged table is shown | The rows of the next page, without their details |
| The history panel is open | One page ahead of "Load more" |

After the first screen is shown and the browser is idle, the first page of each list in the main menu is loaded, one at a time, if the user has the permission for it. A menu link names its list; a link without one loads nothing.

### Per list

A list can also prefetch details on its own **(user)**:

| `rows` | Also loads the details of |
|---|---|
| `'none'` (default) | Nothing more. The triggers above still apply |
| a number, such as `5` | The first rows of each page |
| `'filtered'` | The whole current page, when a search or filter is set |
| `'page'` | The whole current page |

```tsx
<DataTable
  columns={columns}
  list={projects}
  prefetch={{ detail: projectDetail, rows: 'filtered' }}
/>
```

The aggregate's definition says **what** a detail is and how to load it. The page says **how much**. A table without `prefetch` has no detail to load, such as the users page.

Every value of `rows` except `'none'` needs a query that loads many records at once, so that a page of 25 costs one request. The types require it: without such a query in the definition, those values do not compile. The rule for 5 rows uses it when it exists and single requests otherwise.

### Limits

- Fresh data is never loaded again.
- Single requests run at most 2 at a time. A browser has 6 connections per host over HTTP/1.1, and the change stream holds one per tab. **(my call)**
- User interaction goes first and does not wait for that limit. Opening a record that is being prefetched waits for the same request.
- Leaving the page drops what is still waiting. Requests that already run finish, and their results are kept.
- Nothing is prefetched while the stream is disconnected, because the result would count as stale.
- After a minute without input, only interaction prefetches. Otherwise an unattended page would reload details at every change. **(my call)**
- While a list stays open, the same record is loaded again by the list at most once per 5 seconds.
- A record that got a hint while a batch was loading is not stored from that batch.

## Paged lists

`list_projects` becomes the example of a paged list:

- Input gains `page` (from 1), `pageSize` (default 25, at most 100), `sort` and `descending`. Sorting moves to the server for paged lists, with the id as the last sort key, so that rows do not jump between pages.
- Output changes from a list to `{ items, total }`. **This is a breaking change on HTTP.** On MCP a list already arrives as `{ items }`, so the shape only gains `total`, but a call without input now returns 25 projects instead of all. The description says so and tells the agent to page.
- `total` counts only what the caller may see. The `add-access-groups` skill gets this in its table of queries.
- The page, sort order and filter are in the URL. A new filter or sort order returns to page 1. A page past the end shows the last one.

```
 Projects                                   [ New project ]
 [All] [Active] [Archived]
 ┌────────────────────────────────────────────────────────┐
 │ Name ↑            Status     Tasks   Open              │
 │ Apollo            active        12      3     History  │
 │ …                                                      │
 └────────────────────────────────────────────────────────┘
 26–50 of 132                          [ Previous ] [ Next ]
```

Lists that are not paged keep sorting in the browser and do not change: users, webhooks and rules.

A new query, `get_projects(projectIds)` with `projects.read`, returns 1 to 100 projects with their tasks. Ids that do not exist are left out of the result. The projects page uses `rows: 'filtered'`. **(my call)**

## Not built: following only some types

The earlier text let the browser follow only the types in its cache and reconnect when a new one appears. I propose to leave this out. **(changed)**

- Preloading the main menu puts most types in the cache within seconds, so little would be saved.
- A hint for a type that is not cached is about 100 bytes and causes no request.
- Each new type would cost a reconnect, with a replay to cover the gap.

The server already supports `types`, so it can be added when an app has types that change very often and that most users never open.

## Server load

Estimates, not measurements:

- Fewer requests than today: a change refetches the affected queries instead of everything on screen.
- More requests than today: up to 4 menu lists per page load, 1 next page per page viewed, 1 record per row the mouse rests on, and background refetches.
- The largest risk is a type that changes constantly: each browser with that type in its 5 recent lists can refetch each of them every 5 seconds. Raise the interval or lower the limit if this shows in measurements.

## Testing

- **Web (Vitest):**
  - A hint makes the right queries stale, and only those, including extra dependencies.
  - An own change is applied once, and its echo and repeated hints are skipped.
  - Recently viewed: both limits, prefetched data does not count, the interval, and a hidden tab that catches up.
  - Data becomes stale after 10 minutes and after a disconnect.
  - Prefetch: each trigger, each value of `rows`, the limit of 2, priority for interaction, dropped when leaving, nothing while disconnected or unattended, and a hint during a batch.
  - A 403 or 404 drops the data, and another error keeps it.
- **Api:** `aggregates` for one changed root, several and none. Paging, sort order with equal values, total with a filter, limits, and `get_projects` with missing ids. `[Covers]` as usual.
- **By hand:** with alice and bob side by side, rest the mouse on a row and open it: no "Loading…". A change by bob appears for alice, and the browser's network panel shows only the affected requests.

## Documentation

`AGENTS.md` (live updates and frontend rules), and the skills `frontend-feature`, `add-action`, `add-aggregate`, `add-access-groups` and `remove-example`. The phase 2 section of the live updates design gets a link to this document.

## Order of work

Each step is a pull request that is useful by itself:

1. Query definitions and errors. Nothing changes for the user, except how errors are cached.
2. `aggregates` in the execute response, and refetching only what a change affects.
3. Paged `list_projects`.
4. Prefetch by interaction, for 5 rows or fewer, of the next page and of the main menu.
5. Recently viewed.
6. `get_projects` and the `rows` strategies.

## Left to the builder

Module, function and prop names, how a list hands its paging to `DataTable`, the exact paging controls, and the values of `sort`.

## Later

**A search field on the projects page.** The example has only a status filter, so the rule for 5 rows shows its value mostly in apps that add a search.

**Phase 3, encrypted store.** Designed since then in `2026-12-22-encrypted-cache-design.md`, which replaces this paragraph. The direction in the live updates design still holds. The key comes from the server and exists only in memory, so opening the store needs a connection **(user)**. It is built as our own small store in IndexedDB and not with TanStack's persister. It gets its own design after phase 2.
