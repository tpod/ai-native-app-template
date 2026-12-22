# Client Cache and Prefetch Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Records and lists that a user is likely to open are already in the browser, and a change refetches only what it affects.

**Architecture:** Pages keep `useQuery`, with query definitions from `src/web/src/api`. Three plain modules work on the TanStack Query cache: `freshness` applies changes to it, `recent` keeps what the user opened last up to date, and `prefetch` loads data before it is asked for. One React component connects them to the change stream. The Api gains `aggregates` in the execute response and the batch query `get_projects`.

**Tech Stack:** React 19, TanStack Query 5.108, TanStack Table 9, react-router 8, Vitest (no DOM), Playwright (mocked Api), .NET 10, FluentValidation, xUnit v3, Shouldly.

**Spec:** `docs/superpowers/specs/2026-12-21-client-cache-design.md`. Its section "Paged lists" is replaced by `2026-12-21-server-side-lists-design.md`, except for `get_projects`.

## Before Starting

This branch is stacked on the pull request for server-side lists, once that one is ready to merge. Its web part builds on the list toolkit of `2026-12-21-ux-base-2-lists-and-states.md`, so this plan names files from that toolkit: `list-view.tsx`, `query-view.tsx`, `use-action-preview.ts`.

- [ ] Rebase `feat/client-cache` onto the head of the server-side lists branch. Run `npm ci` in `src/web`.
- [ ] Run `scripts/verify.sh`. Expected: `VERIFY OK`, before any change.
- [ ] Read how the base names these, and use its names where they differ from this plan: the function that turns list state into the input of `list_projects`, how `ListView` receives `total` and `page`, and the hook that keeps list state in the URL.
- [ ] If the base holds only the Api part, or lacks the toolkit, note in the ledger which files take the place of the ones above. Everything in this plan can still be built except the next page in the UI, which needs paging controls: build and test `nextPage` in `prefetch-plan.ts`, and leave its call to the web part.

## Decisions That Refine the Spec

1. **Project definitions are in `api/project-queries.ts`**, not in `api/queries.ts`, so that `skill:remove-example` can delete a file.
2. **One pull request** instead of the spec's six, as the user asked. Tasks are committed separately.
3. **`aggregates` comes from the history rows of the execute.** The stream sends hints from the same rows, so the ids and versions match.
4. **Before the first `hello` the stream counts as disconnected**, so nothing is prefetched and nothing counts as fresh until then.
5. **An own change always applies, also when its echo came first.** Only hints are skipped by version. Otherwise a dialog could close over old data.
6. **History loads one page ahead inside the same infinite query**, and the panel shows one page less than it holds.

## Global Constraints

- The numbers, all in `src/web/src/lib/cache-config.ts`: fresh 10 min; stale after 10 s disconnected; dropped after 4 h; 20 recent records; 5 recent lists; a recent item or a listed detail refetches at most once per 5 s; hover 80 ms; a list of 5 rows or fewer; 2 single requests at a time; session refreshed after 5 min without a counted request. "Unattended" is `isBackground()`: a minute without input.
- `['session']` and `['preview', …]` keep their keys and always have `staleTime` 0.
- A prefetch uses the same query definition as the page, so also the same access checks. Previews are never prefetched.
- A running request is followed by another one, never cancelled, as `refetchData` does today. Only `reset` cancels.
- Logic is in modules that import neither React nor the DOM at load. Vitest runs without a DOM.
- Nothing in `lib/` except `nav.ts` imports a definition of an aggregate.
- Framework tests use Users, Webhooks and Rules. Only `projects.spec.ts` and `project-queries.test.ts` use Projects.
- No new package. Look up library APIs before use (AGENTS.md, "Docs-lookup rule").
- Commit after each task, with the attribution trailer.

## Review Focus

1. **A hint arrives while a prefetch for that record is running, and nobody has the page open.** The old answer must not end up as fresh for 10 minutes. Test in Task 3.
2. **A refetch answers 403 on a page where a list is open too.** Only the refused query loses its data. Test in Task 1.
3. **The user filters a list down to 3 rows and types on.** Rows of the earlier answer, shown dimmed, must not be prefetched. Test in Task 5.
4. **A failed "one page ahead" in the history panel.** The entries stay, and the error shows only after "Load more". Test in Task 5.
5. **A tab that was hidden for an hour while records changed.** It catches up once per query when shown, not once per change. Test in Task 6.

## File Structure

| File | Responsibility |
|---|---|
| `src/web/src/lib/cache-config.ts` | The numbers above |
| `src/web/src/api/problem-error.ts` | `ProblemError`, and when to retry |
| `src/web/src/api/queries.ts` | Key helpers, `defineRecord`, `defineList`, and the framework's queries |
| `src/web/src/api/project-queries.ts` | The queries of the example |
| `src/web/src/lib/query-client.ts` | Creates the `QueryClient`: defaults, and dropping refused data |
| `src/web/src/lib/freshness.ts` | Which queries a change affects; versions already applied; connected or not |
| `src/web/src/lib/refetch.ts` | How affected queries are refetched (exists) |
| `src/web/src/lib/recent.ts` | Recently viewed records and lists |
| `src/web/src/lib/prefetch.ts` | Queue, limits, batches |
| `src/web/src/lib/prefetch-plan.ts` | Which rows and which page a list prefetches |
| `src/web/src/lib/row-intent.ts` | Hover, focus and press on a row |
| `src/web/src/lib/cache-context.ts` | Gives components the freshness and the prefetcher |
| `src/web/src/hooks/use-list-prefetch.ts` | Connects a list on screen to the prefetcher |
| `src/web/src/components/live-updates.tsx` | Connects the stream, the session and the modules (exists) |
| `src/AppTemplate.Api/Actions/Responses.cs`, `ActionPipeline.cs` | `aggregates` |
| `src/AppTemplate.Api/Features/Projects/GetProjects.cs` | The batch query |

---

### Task 1: Query definitions and errors

**Files:**
- Create: `src/web/src/api/problem-error.ts`, `queries.ts`, `project-queries.ts`, `src/web/src/lib/cache-config.ts`, `src/web/src/lib/query-client.ts`
- Modify: `src/web/src/api/session.ts` (guard `window.addEventListener` as `background.ts` does), `main.tsx`, `query-view.tsx`, `history-panel.tsx`, `webhook-deliveries-sheet.tsx`, `webhook-create-dialog.tsx`, every page that calls `useQuery`, `src/web/src/lib/refetch.ts`
- Test: `src/web/src/lib/query-client.test.ts`, `src/web/src/api/queries.test.ts`, `src/web/src/api/project-queries.test.ts`, `src/web/e2e/states.spec.ts`

**Interfaces:**

```ts
// api/problem-error.ts
export class ProblemError extends Error { readonly problem: Problem }
/** Runs a query and throws a ProblemError instead of returning `{ problem }`. */
export function readQuery<N extends QueryName>(name: N, input: QueryInput<N>): Promise<QueryResult<N>>
export function problemOf(error: unknown): Problem | undefined

// api/queries.ts
export type CacheMeta = {
  /** Aggregate types besides the key's own whose changes make this query stale. */
  alsoShows?: readonly string[]
  /** Opening it counts as viewed. */
  viewed?: boolean
}
export const keys = {
  list: (type: string, name: QueryName, input: unknown) => [type, 'list', name, input] as const,
  item: (type: string, id: string, name: QueryName) => [type, 'item', id, name] as const,
  app: (name: QueryName, input: unknown = {}) => ['app', name, input] as const,
}
export function defineList<N extends QueryName>(type: string, name: N, options?: { alsoShows?: readonly string[] }):
  (input: QueryInput<N>) => /* queryOptions */
export function defineRecord<T>(type: string, name: QueryName, read: (id: string) => Promise<T>, options?: { alsoShows?: readonly string[] }):
  RecordDefinition<T>
export type RecordDefinition<T> = { query: (id: string) => /* queryOptions of T */ }

export const userList, webhookList            // defineList
export const ruleList, webhookEvents          // keys.app
export const webhookDeliveries: (id: string)  // keys.item('WebhookSubscription', id, 'list_outbox_deliveries'), staleTime 0
export const historyOf: (type: string, id: string) // infiniteQueryOptions, keys.item(type, id, 'get_history'), alsoShows ['User']

// api/project-queries.ts
export const projectList   // defineList('Project', 'list_projects')
export const projectDetail // defineRecord('Project', 'get_project', …)

// lib/query-client.ts
export function createQueryClient(staleTime?: (query: Query) => number): QueryClient
```

`CacheMeta` is registered as `queryMeta` through TanStack's `Register`. `defineList` and `defineRecord` set `viewed: true`.

- [ ] **Step 1: Write the failing tests**

`query-client.test.ts`, with a real `QueryClient`, a `QueryObserver` and query functions that throw:

```ts
test('drops the data when a refetch is refused', …)           // for 403 and 404: data undefined, error is the ProblemError
test('keeps the data when a refetch fails otherwise', …)      // 500 and a TypeError: data kept, error set
test('drops only the refused query', …)                       // a second query keeps its data
test('does not retry a problem below 500', …)                 // 422: the query function ran once
test('retries a problem of 500 and no answer once', …)        // ran twice
test('loads again when a refused query is opened again', …)
```

`queries.test.ts` checks the keys literally, for example `userList({ page: 2 }).queryKey` equals `['User', 'list', 'list_users', { page: 2 }]`, `historyOf('User', 'u1').queryKey` equals `['User', 'item', 'u1', 'get_history']`, and that history is not `viewed`. `project-queries.test.ts` does the same for both project queries. In `states.spec.ts` add: a refetch that answers 500 with a problem shows the alert above the rows, and one that answers 404 replaces them with "Not found".

- [ ] **Step 2:** Run `npm run test -- query-client queries`. Expected: FAIL, modules not found.

- [ ] **Step 3: Implement**

  - `readQuery` calls `runQuery` and throws. `runQuery` stays exported for nothing else; make it private if no caller is left.
  - `createQueryClient` keeps today's defaults (`networkMode: 'always'`), sets `gcTime` to 4 h, and `retry: (count, error) => count < 1 && !(problem below 500)`. A `QueryCache` with `onError` drops refused data with `query.setState({ data: undefined })`. The observer then reports `status: 'error'` without data.
  - `QueryView` takes the query of `T` instead of `Result<T>`. Without data: 404, 403, another problem and no answer as today, now from `problemOf(error)`. With data: `<ProblemAlert>` or `<LoadError>` above the content.
  - Replace each inline `queryKey`/`queryFn` in pages and panels with a definition. After this, `git grep -n "queryKey: \[" src/web/src -- ':!*.test.ts'` finds only `session` and `preview`.
  - Until Task 3, `use-action-preview.ts` still refetches everything and `staleTime` stays 0.

- [ ] **Step 4:** Run `scripts/verify.sh web` and `scripts/verify.sh e2e`. Expected: `STAGE OK` twice.
- [ ] **Step 5: Commit** — `refactor(web): define every cached query once and throw problems`

---

### Task 2: `aggregates` in the execute response

**Files:**
- Modify: `src/AppTemplate.Api/Actions/Responses.cs`, `ActionPipeline.cs` (the `return new ExecuteResponse` at the end of `ExecuteCoreAsync`), `src/web/openapi.json` and `schema.d.ts` (generated), `src/web/e2e/fixtures.ts` (default execute answer gets `aggregates: []`)
- Test: `tests/AppTemplate.Api.Tests/Actions/MultiAggregateTests.cs`, one MCP test beside the existing execute tests in `tests/AppTemplate.Api.Tests/Mcp/`

**Interfaces:**

```csharp
/// <param name="Aggregates">Every aggregate root the execute changed, with its new version; empty when it changed nothing.</param>
public sealed record ExecuteResponse(string Action, object Result, IReadOnlyList<Change> Changes, IReadOnlyList<ChangedAggregate> Aggregates);

/// <summary>Named as in the change stream and in history.</summary>
public sealed record ChangedAggregate(string Type, string Id, int Version);
```

- [ ] **Step 1: Write the failing tests**

```csharp
Execute_EditTwoNotes_ReturnsBothAggregatesWithTheirNewVersions   // two entries, version 2, ids of both notes, type as in History
Execute_EditOneNote_ReturnsThatAggregate                          // one entry
Execute_NothingChanged_ReturnsNoAggregates                        // no-op edit: []
Execute_SeveralEventsOnOneNote_ReturnsItOnce                      // use or add a fixture action that raises two events
```

The first compares `type` and `id` with the `History` rows. The MCP test reads `aggregates` from `structuredContent`.

- [ ] **Step 2:** Run `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~MultiAggregateTests"`. Expected: the new tests FAIL, `aggregates` not found.
- [ ] **Step 3: Implement** — declare `historyRows` before the `if`, and return one `ChangedAggregate` per distinct type and id, in the order of the rows.
- [ ] **Step 4:** Run `scripts/update-openapi.sh`, then `npm run gen:api` in `src/web`. `git diff src/web/openapi.json` shows only the new member and schema. Run `scripts/verify.sh api` and `scripts/verify.sh web`. Expected: `STAGE OK` twice.
- [ ] **Step 5: Commit** — `feat(actions): name the changed aggregates in the execute response`

---

### Task 3: Refetch only what a change affects

**Files:**
- Create: `src/web/src/lib/freshness.ts`, `src/web/src/lib/cache-context.ts`
- Modify: `src/web/src/lib/live-updates.ts`, `refetch.ts`, `background.ts`, `query-client.ts`, `src/web/src/components/live-updates.tsx`, `src/web/src/hooks/use-action-preview.ts`, `src/web/src/App.tsx`, `src/web/src/main.tsx`, `src/web/e2e/fixtures.ts` (`change` sends a version that rises per call)
- Test: `src/web/src/lib/freshness.test.ts`, `refetch.test.ts`, `live-updates.test.ts`, `background.test.ts`, `src/web/e2e/lists.spec.ts`

**Interfaces:**

```ts
// lib/freshness.ts
export type Hint = { type: string; id: string; version: number }
export type Freshness = {
  /** Another user's changes, from the stream. Skips versions already applied. */
  hinted(hints: Hint[]): Promise<void>
  /** This user's own change. Resolves when what is on screen has been refetched. */
  executed(aggregates: Hint[]): Promise<void>
  /** Everything is stale; forgets the versions. */
  reset(clear: boolean): Promise<void>
  /** The first `hello`: all that was read before it may be old. */
  started(): Promise<void>
  connected(connected: boolean): void
  /** Connected, or lost for less than 10 s. */
  isFollowing(): boolean
  staleTime(query: Query): number
  /** Whether this record changed, or everything was reset, after the mark was taken. */
  mark(): number
  changedSince(mark: number, type: string, id: string): boolean
  /** Called with the queries a change made stale that are not on screen. Returns the unsubscribe. */
  onStale(listener: (queries: Query[]) => void): () => void
}
export function createFreshness(client: QueryClient, options?: { ownUserId?: string; refreshSession?: () => Promise<unknown> }): Freshness
export function isAffected(query: Query, hint: Hint): boolean

// lib/refetch.ts
/** As refetchData today, for these queries only. */
export function refetchQueries(client: QueryClient, queries: Query[]): Promise<void>

// lib/live-updates.ts: replaces onChange
onStart: () => void
onHints: (hints: Hint[]) => void
onConnection: (connected: boolean) => void

// lib/background.ts
export function noteRequest(): void          // called by post() and fetchSession() for a request that counts as use
export function lastUse(): number
```

- [ ] **Step 1: Write the failing tests**

`freshness.test.ts`, with fake timers and a real `QueryClient`:

```ts
test('a hint affects the record, the lists of its type and queries that also show the type', …)
test('a hint leaves other records, other types, app data, previews and the session alone', …)
test('an affected query on screen is refetched, one that is not is only stale', …)
test('a request running when the hint comes is followed by another, also off screen', …)   // Review Focus 1: ends stale, not fresh
test('a hint with a version already applied does nothing', …)       // same and lower version
test('an own change applies although its echo came first', …)
test('the echo of an own change does nothing', …)
test('a reset forgets the versions', …)
test('a change to the own user refreshes the session, one to another user does not', …)
test('data is fresh for 10 minutes while following', …)
test('data is stale before the first hello and 10 seconds after the connection is lost', …)
test('app data, previews and the session are always stale', …)
test('changedSince sees a hint, an own change and a reset, and not an earlier hint', …)
```

`live-updates.test.ts`: hints within the merge window arrive as one call with the highest version per record; the first `hello` calls `onStart` and later ones do not; `error` calls `onConnection(false)` and `hello` calls `onConnection(true)`; a `reset` drops hints that wait. `background.test.ts`: `noteRequest` moves `lastUse` only when attended. `lists.spec.ts`: on the users page a change to a `User` asks for `list_users` again, and one to a `WebhookSubscription` does not.

- [ ] **Step 2:** Run `npm run test -- freshness live-updates refetch background`. Expected: FAIL.

- [ ] **Step 3: Implement**

  - `isAffected`: `key[0] === type && (key[1] === 'list' || key[2] === id)`, or `meta.alsoShows` includes the type.
  - `refetchQueries` keeps the follow-up logic and `followedUp` of `refetchData`. A query that is off screen and running is invalidated once it settles.
  - `staleTime`: 0 for `session`, `preview` and `app`; 0 when not following; otherwise 10 min. `createQueryClient` takes it as default, and `webhookDeliveries` keeps its own 0. The client is created before the session is known, so `main.tsx` passes a function that reads the current `Freshness`.
  - `use-action-preview.ts`: replace `invalidateQueries` with `freshness.executed(result.data.aggregates)`.
  - `App.tsx`: on a change of `pathname` or `search`, refresh the session when `lastUse()` is more than 5 min ago.
  - `ListView` and pages do not change.

- [ ] **Step 4:** Run `scripts/verify.sh web` and `scripts/verify.sh e2e`. Expected: `STAGE OK` twice. Browser tests that relied on "every query is refetched" now send a hint of the right type.
- [ ] **Step 5: Commit** — `feat(web): refetch only what a change affects`

---

### Task 4: The prefetcher

**Files:**
- Create: `src/web/src/lib/prefetch.ts`, `src/web/src/lib/prefetch-plan.ts`, `src/web/src/lib/row-intent.ts`
- Test: one test file for each

**Interfaces:**

```ts
// lib/prefetch.ts
export type Prefetcher = {
  /** The user points at it: at once, outside the limit, also when unattended. */
  now(options: AnyQueryOptions): void
  /** In turn, at most 2 at a time. The scope is the page or list that asks. */
  later(scope: object, options: AnyQueryOptions[]): Promise<void>
  /** The details of a list's rows; in one request when the definition can. At most once per 5 s per record and scope. */
  details<T extends { id: string }>(scope: object, definition: RecordDefinition<T>, ids: string[]): void
  /** Forgets what still waits for this scope. */
  leave(scope: object): void
}
export function createPrefetcher(client: QueryClient, freshness: Freshness, isUnattended?: () => boolean): Prefetcher

// lib/prefetch-plan.ts
export type Rows = 'none' | 'filtered' | 'page' | number
export function rowsToPrefetch(list: { ids: string[]; total: number; filtered: boolean; rows: Rows }): string[]
export function nextPage(list: { page: number; pageSize: number; total: number }): number | undefined

// lib/row-intent.ts
export function createRowIntent(prefetch: (id: string) => void): { enter(id: string): void; leave(): void; act(id: string): void }

// api/queries.ts
export type BatchRecordDefinition<T extends { id: string }> = RecordDefinition<T> & {
  type: string
  readMany: (ids: string[]) => Promise<T[]>
}
```

- [ ] **Step 1: Write the failing tests**

```ts
// prefetch-plan.test.ts
rowsToPrefetch: total 5 → all, for every value of rows; total 6 → [] for 'none', first 2 for 2, all ids for 'page';
                'filtered' → all ids when filtered, [] when not; total 0 → []; total 5 on a page past the end → []
nextPage: { page: 1, pageSize: 25, total: 26 } → 2; total 25 → undefined; page 9 of 2 → undefined

// row-intent.test.ts, fake timers
enter prefetches after 80 ms, not after 79; leave before that prefetches nothing; entering another row restarts;
act prefetches at once, and the hover that was waiting does not prefetch again

// prefetch.test.ts
test('fresh data is not loaded again', …)
test('runs two at a time, in the order asked', …)
test('now does not wait for the two that run', …)
test('a page that opens a record being prefetched shares its request', …)    // query function ran once
test('leaving drops what waits and keeps what runs', …)
test('loads nothing while not following, also not with now', …)
test('unattended, only now loads', …)
test('a failed prefetch rejects nothing and the next one still runs', …)
test('details use one request when the definition can read many', …)
test('details without readMany use single requests', …)
test('a list loads the same record again at most once per 5 seconds, and then the newest', …)
test('a batch stores every record under the key a page uses, with its meta', …)
test('a batch does not store a record that changed while it ran', …)         // also after a reset
test('a batch does not store a record that a page is loading or has loaded since', …)
test('a batch of more than 100 ids is split', …)
```

- [ ] **Step 2:** Run `npm run test -- prefetch row-intent`. Expected: FAIL, modules not found.

- [ ] **Step 3: Implement**

  - Single requests go through `client.prefetchQuery`, which skips fresh data, shares a running request and swallows errors.
  - A batch takes `freshness.mark()` and the time before it starts. Each result is stored with `client.getQueryCache().build(client, client.defaultQueryOptions(definition.query(id)))` and `setData`, because `setQueryData` would create a query without `meta` and `queryFn`. It is skipped when `changedSince` is true, when the query is fetching, or when its `dataUpdatedAt` is not older than the batch.
  - Records that are fresh or running are left out of the batch. Ids missing from the answer are ignored.
  - A record asked for within the 5 s is asked for once when they are over, unless the scope has left.
  - A batch counts as one of the two requests.

- [ ] **Step 4:** Run `npm run test`. Expected: PASS.
- [ ] **Step 5: Commit** — `feat(web): add a prefetcher with limits and batches`

---

### Task 5: Prefetch by interaction, small lists, next page, history and menu

**Files:**
- Create: `src/web/src/hooks/use-list-prefetch.ts`
- Modify: `src/web/src/components/data-table.tsx`, `list-view.tsx`, `history-panel.tsx`, `live-updates.tsx`, `src/web/src/lib/nav.ts`, `src/web/src/pages/projects-page.tsx`, `src/web/e2e/fixtures.ts`
- Test: `src/web/src/lib/nav.test.ts`, `src/web/e2e/projects.spec.ts`, `src/web/e2e/lists.spec.ts`, `src/web/e2e/dialogs.spec.ts` or where the history panel is tested

**Interfaces:**

```ts
// data-table.tsx
/** The user points at a row (`rest`: the mouse is over it) or acts in it. */
onRowIntent?: { enter(id: string): void; leave(): void; act(id: string): void }

// list-view.tsx, passed on by the page
prefetch?: ListPrefetch
export type ListPrefetch =
  | { detail: RecordDefinition<any>; rows?: 'none' }
  | { detail: BatchRecordDefinition<any>; rows: Rows }

// hooks/use-list-prefetch.ts
export function useListPrefetch(list: { ids: string[]; total: number; filtered: boolean; stale: boolean; updatedAt: number; prefetch?: ListPrefetch; next?: AnyQueryOptions }): RowIntent | undefined

// lib/nav.ts
/** The list this page shows first. Loaded ahead when the browser is idle. */
preload?: () => AnyQueryOptions
```

- [ ] **Step 1: Write the failing tests**

`fixtures.ts` first: the lists behind the main menu get an empty default answer, because the app now asks for them on every page. All other requests without a mock still fail the test.

```ts
// projects.spec.ts; total 30 unless stated
test('resting the mouse on a row loads the project, and opening it shows it at once', …)   // get_project answers after 1 s: heading visible within 200 ms of the click, no status "Loading"
test('focus in a row loads the project', …)
test('a list of five projects loads all five, one of six loads none', …)
test('the next page is loaded ahead, without its projects', …)       // list_projects asked for page 2, get_project 0 times
test('rows of the previous filter are not loaded', …)                // Review Focus 3: dimmed 3 rows, answer delayed: 0 requests for them
test('the menu loads the lists the user may open, once', …)
// framework
test('history shows 50 entries, and "Load more" shows the next 50 without a wait', …)
test('a failed page ahead leaves the entries, and the error shows after "Load more"', …)   // Review Focus 4
```

`nav.test.ts`: `visibleNav` leaves out the preload of a link the user may not follow, and the preload key of each list page equals the key its page uses with an empty address.

- [ ] **Step 2:** Run `npx playwright test projects lists dialogs`. Expected: the new tests FAIL.

- [ ] **Step 3: Implement**

  - `DataTable` puts on each row: `onPointerEnter` (mouse only) → `enter`, `onPointerLeave` → `leave`, `onFocusCapture` and `onPointerDownCapture` → `act`. Without `onRowIntent` it adds none.
  - `useListPrefetch` runs when `ids` or `updatedAt` change, does nothing while `stale`, and calls `leave` on unmount. The scope is one object per mounted list.
  - `next` is the page's own list definition with `page + 1`, built by the function that builds the current input, so that the key matches.
  - `ListView` takes `total` and `filtered` from what it shows: the server's `total` for a paged list, the filtered rows for one that is loaded in full.
  - The history panel holds `shown` (starts at 1). It fetches the next page when `pages.length === shown`, there is a next page, and somebody is at the page. "Load more" adds 1 to `shown`. The error of a next page shows only when `shown > pages.length`.
  - The menu loads once per page load: after the first `hello`, when `client.isFetching()` is 0, in `requestIdleCallback` (`setTimeout` where that is missing), one at a time through `later`.
  - `projects-page.tsx` passes `prefetch={{ detail: projectDetail }}`. Projects, Users and Webhooks get `preload`; Rules has data of no aggregate, which counts as stale at once, so it gets none.

- [ ] **Step 4:** Run `scripts/verify.sh web` and `scripts/verify.sh e2e`. Expected: `STAGE OK` twice.
- [ ] **Step 5: Commit** — `feat(web): load records and pages before they are opened`

---

### Task 6: Recently viewed

**Files:**
- Create: `src/web/src/lib/recent.ts`
- Modify: `src/web/src/components/live-updates.tsx`
- Test: `src/web/src/lib/recent.test.ts`

**Interfaces:**

```ts
/** Follows what is opened and refetches it in the background when a change makes it stale. Returns the stop function. */
export function keepRecentFresh(client: QueryClient, freshness: Freshness, page?: { isVisible(): boolean; onVisible(listener: () => void): () => void }): () => void
```

- [ ] **Step 1: Write the failing tests**

```ts
test('refetches a record the user opened and left when it changes', …)
test('keeps the last 20 records and the last 5 lists, across types', …)     // the 21st record pushes out the first; lists stay
test('opening one again moves it to the front', …)
test('the same list with another filter counts as another list', …)
test('prefetched data, history and data of no aggregate do not count', …)
test('refetches one query at most once per 5 seconds, and once more after a burst', …)
test('a hidden page waits, and catches up once per query when shown', …)    // Review Focus 5: 3 changes, 1 request
test('does not refetch a query that has left the cache', …)
test('does not refetch what is on screen again', …)
```

- [ ] **Step 2:** Run `npm run test -- recent`. Expected: FAIL.
- [ ] **Step 3: Implement** — subscribe to the query cache's `observerAdded` events and record queries whose `meta.viewed` is true, in two lists ordered by last opened. `freshness.onStale` marks them as due. Refetch with `client.refetchQueries({ queryKey, exact: true, type: 'inactive' }, { cancelRefetch: false })`. Visibility comes from `document` in the component, not in the module.
- [ ] **Step 4:** Run `scripts/verify.sh web` and `scripts/verify.sh e2e`. Expected: `STAGE OK` twice.
- [ ] **Step 5: Commit** — `feat(web): keep recently viewed records and lists up to date`

---

### Task 7: `get_projects` and the strategies per list

**Files:**
- Create: `src/AppTemplate.Api/Features/Projects/GetProjects.cs`, `tests/AppTemplate.Api.Tests/Features/Projects/GetProjectsTests.cs`
- Modify: `ProjectValidators.cs`, `src/web/openapi.json` and `schema.d.ts` (generated), `src/web/src/api/project-queries.ts`, `src/web/src/pages/projects-page.tsx`
- Test: `src/web/e2e/projects.spec.ts`

**Interfaces:**

```csharp
public sealed record GetProjectsInput(IReadOnlyList<Guid> ProjectIds);

[Query("get_projects", "Get up to 100 projects with their tasks by id, in the order asked. Ids that do not exist are left out of the result.", Permission = "projects.read")]
public sealed class GetProjects : IQuery<GetProjectsInput, IReadOnlyList<ProjectDto>>
```

- [ ] **Step 1: Write the failing tests**

```csharp
[Covers("get_projects", Case.HappyPath)]     Query_TwoIds_ReturnsBothWithTasksInTheOrderAsked
                                             Query_UnknownId_LeavesItOut
                                             Query_SameIdTwice_ReturnsItOnce
[Covers("get_projects", "validation.failed")] Query_NoIds_ReturnsFieldError            // projectIds, project_ids.empty
                                             Query_MoreThan100Ids_ReturnsFieldError    // projectIds, project_ids.too_many
                                             Query_100Ids_Succeeds
```

In `projects.spec.ts`: with a status filter and 30 matches, the page asks for `get_projects` once and for `get_project` never, and opening a row then shows it at once; without a filter it asks for neither. A list of 5 uses one `get_projects`; change the test of Task 5 to match.

- [ ] **Step 2:** Run `dotnet test --project tests/AppTemplate.Api.Tests --filter "FullyQualifiedName~GetProjectsTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the query with `AsNoTracking().Include(p => p.Tasks)`. Order in memory. Suggestions: "Pass at least one id from list_projects." and "Ask for at most 100 projects at a time." A missing `projectIds` is a field error too, not a crash. Regenerate the client. `projectDetail` gets `readMany`, and the page passes `rows: 'filtered'`.
- [ ] **Step 4:** Add a type test in `project-queries.test.ts`: `// @ts-expect-error` on `{ detail: <a RecordDefinition without readMany>, rows: 'page' }`.
- [ ] **Step 5:** Run `scripts/verify.sh api`, `web` and `e2e`. Expected: `STAGE OK` three times.
- [ ] **Step 6: Commit** — `feat(projects): load the details of a filtered page in one request`

---

### Task 8: Documentation and the final check

**Files:**
- Modify: `AGENTS.md` ("Live updates", "Frontend rules", the preview protocol's execute response), `.claude/skills/{frontend-feature,add-action,add-aggregate,add-access-groups,remove-example}/SKILL.md`, the spec (status, and a line that "Paged lists" is replaced)

- [ ] **Step 1: Write**

  - `AGENTS.md`: every cached query is defined in `src/web/src/api/*queries.ts`; a definition that shows data of another type names it in `alsoShows`, **or it shows old data**; what refetches when; how long data stays, with a pointer to `cache-config.ts`; `aggregates` in the execute response.
  - `frontend-feature`: section 3 shows a definition instead of an inline key, the `alsoShows` rule at that step, errors through `QueryView`, and `prefetch` with a table of the values of `rows` and when to choose each.
  - `add-action`: an optional batch query for `rows`. `add-aggregate`: the definitions file and `preload` in `nav.ts`. `add-access-groups`: a batch query needs `VisibleTo` and leaves out what the caller may not see. `remove-example`: delete `project-queries.ts` and its test, and the `preload` in `nav.ts`.

- [ ] **Step 2:** Follow `skill:remove-example` in a throwaway worktree far enough to run `npm run typecheck` and `npm run test` there. Expected: both pass. Remove the worktree with `git worktree remove`.
- [ ] **Step 3:** Run `scripts/verify.sh`. Expected: `VERIFY OK`.
- [ ] **Step 4: Check by hand** — start the AppHost, sign in as alice and bob on their own host names. Rest the mouse on a project and open it: no loading state. Rename it as bob: alice sees it within about a second, and the Api log shows only the affected queries. Stop the AppHost.
- [ ] **Step 5: Commit** — `docs: describe the client cache and prefetch`

## Delivery

- [ ] One review of the whole branch, then fix what is important.
- [ ] Push, and open a pull request whose base is the server-side lists branch. When that branch merges, change the base to `main`.
- [ ] Ask CodeRabbit for a review with a comment, because it skips pull requests whose base is not the default branch. Answer and resolve every comment.
- [ ] Do not merge. The user has not asked for it.
