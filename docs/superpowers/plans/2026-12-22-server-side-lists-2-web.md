# Server-side Lists, Part 2: Web Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The Users and Projects pages search, filter, count, sort and page on the server, through one component that any paged query can use.

**Architecture:** The address stays the only store of what a list shows, and now also holds the page. A hook turns that state into the query's input and runs it. A new `<PagedListView>` shows the answer with the existing `<ListToolbar>` and `<DataTable>`, plus page controls. `<ListView>` stays as it is for lists that load in full.

**Tech Stack:** React 19, react-router 8, TanStack Query 5 and Table v9, Tailwind v4, shadcn/ui, Vitest, Playwright, axe.

**Spec:** `docs/superpowers/specs/2026-12-21-server-side-lists-design.md`, sections "The contract" and "The web part".

**Branch:** `feat/server-side-lists-web`, on top of `feat/server-side-pagination` (PR #36). Its pull request targets that branch. Merge it there first, then merge #36 into `main`, so `main` never has the Api part alone.

## Global Constraints

- Run every npm and shadcn command from `src/web`.
- No change to the Api, `openapi.json` or `schema.d.ts`.
- Never edit files in `src/web/src/components/ui/`. Tailwind semantic tokens only, no custom CSS.
- The address format does not change: `?search=a&status=active&sort=-openTaskCount`, plus `page=3`, left out for page 1. Existing links keep working.
- Changes to the list replace the history entry and keep other parameters and the router state.
- Pages ask for 25 rows and for counts. The user cannot choose a page size.
- `<ListView>` and its pages (Rules, Webhooks, the tasks of a project) behave exactly as before.
- Framework browser tests use Users, Rules and Webhooks. Only `projects.spec.ts` uses the Projects example, so `skill:remove-example` keeps working.
- Below `md`, rows stay cards. Nothing scrolls sideways at 375 px.
- Look up library APIs in Context7 and confirm them in `node_modules`. TanStack Table's own notes are in `node_modules/@tanstack/table-core/skills/table-features/references/client-vs-server.md`.

## Decisions Where the Spec Is Open

- **A component of its own, `<PagedListView>`**, instead of a mode of `<ListView>`. `<ListView>` needs all rows and functions that read them (`searchIn`, `valuesOf`). A paged list has neither, and it must run its query from the list's state.
- **A page names its sortable columns with the server's names**: `sorts={{ openTaskCount: 'open_task_count' }}`. The type comes from the Api, so a renamed sort fails the type check. Turning camelCase into snake_case by rule would fail only at run time.
- **The toolbar stays on the page while the answer changes**, also when it is an error. Otherwise a failed request would take away the search box someone is typing in. It is left out only while there is no answer to an unfiltered list, and for a list that is truly empty.
- **The answer remembers what was asked** (its page, and whether anything narrowed it). While the next answer loads, the old rows are on screen, and the range and the empty state must describe those rows, not the new address.
- **Previous and Next use `aria-disabled`**, not `disabled`, because a button that becomes disabled loses keyboard focus.
- **A new page starts at the top**: the list scrolls into view when its top is above the screen. On a phone, 25 cards are several screens long.
- **Changing the page replaces the history entry**, as search and filters do, so Back leaves the list.

## Review Focus

1. **The last row of the last page is removed**, here or by another user: the app goes to the new last page instead of showing an empty one. Test in Task 3.
2. **Clearing a search that matched nothing:** "No users yet" must not flash, and the search box keeps focus. Test in Task 3.
3. **A hand-made address,** such as `?page=0`, `?page=abc`, `?page=99999999` or a search of 300 characters or with a NUL: the list shows, never `validation.failed`. Test in Task 1.
4. **Typing quickly, then an answer that never comes:** one request per pause and not per key, and the search box stays usable with the error below it. Test in Task 3.
5. **Opening a record from page 3 and going back through the breadcrumb:** page 3 again. Test in Task 4.

## File Structure

| File | Responsibility |
|---|---|
| `src/web/src/lib/list-state.ts` | Also reads and writes `page`; the settings both kinds of list share |
| `src/web/src/lib/paged-list.ts` | Pure functions: the query's input, the last page, "26–50 of 120" |
| `src/web/src/hooks/use-paged-list.ts` | Runs a paged query from the list's state; leaves a page that no longer exists |
| `src/web/src/hooks/use-hidden-columns.ts` | The hidden columns of a list, moved out of `<ListView>` so both lists share it |
| `src/web/src/components/pager.tsx` | Previous, "Page 2 of 5", Next |
| `src/web/src/components/paged-list-view.tsx` | Toolbar, states, table and pager of a paged query |
| `src/web/src/components/data-table.tsx` | New prop `sortedByServer` |
| `src/web/src/components/list-toolbar.tsx` | Takes the text "3 of 24" or "26–50 of 120" from its list |

---

### Task 1: The page in the address

**Files:**
- Modify: `src/web/src/lib/list-state.ts`, `src/web/src/hooks/use-list-state.ts`
- Test: `src/web/src/lib/list-state.test.ts`

**Interfaces:**
- Produces:

```ts
export type FilterChoice = { id: string; label: string; options: FilterOption[] } // no `page` as id either
export type ListFilter<T> = FilterChoice & { valuesOf: (row: T) => readonly string[] }
/** What reading and writing the address needs. */
export type ListSettings = { filters: FilterChoice[]; sortable: string[]; privateSearch?: boolean; paged?: boolean }
export type ListConfig<T> = ListSettings & { searchIn: (row: T) => readonly string[]; filters: ListFilter<T>[] }
export type ListState = { search: string; filters: Record<string, string[]>; sort?: Sort; page: number }
export function readListState(params: URLSearchParams, settings: ListSettings): ListState
export function writeListState(params: URLSearchParams, state: ListState, settings: ListSettings): URLSearchParams
export const MAX_SEARCH = 200
// use-list-state.ts
export function useListState(settings: ListSettings): { state: ListState; set: (change: Partial<ListState>) => void; reset: () => void }
```

- [ ] **Step 1: Write the failing tests.** Existing expectations gain `page: 1`. New cases, with `paged = { ...config, paged: true }`:

```ts
it.each(['0', '-1', 'abc', '1.5', '99999999', ''])('reads page=%s as the first page', (page) => {
  expect(readListState(new URLSearchParams({ page }), paged).page).toBe(1)
})
it('reads and writes the page of a paged list only', () => {
  expect(readListState(new URLSearchParams('page=3'), paged).page).toBe(3)
  expect(readListState(new URLSearchParams('page=3'), config).page).toBe(1)
  expect(writeListState(new URLSearchParams(), { search: '', filters: {}, page: 3 }, paged).toString()).toBe('page=3')
  expect(writeListState(new URLSearchParams('page=3'), { search: '', filters: {}, page: 1 }, paged).toString()).toBe('')
  expect(writeListState(new URLSearchParams('page=3'), { search: '', filters: {}, page: 1 }, config).toString()).toBe('page=3')
})
it('cuts what the server would refuse from the search of a paged list', () => {
  expect(readListState(new URLSearchParams({ search: 'x'.repeat(300) }), paged).search).toHaveLength(200)
  expect(readListState(new URLSearchParams({ search: 'a\0b' }), paged).search).toBe('ab')
})
```

- [ ] **Step 2: Run them.** `npx vitest run --dir src list-state`. Expected: the new cases fail.
- [ ] **Step 3: Implement.** A page is `/^[1-9]\d{0,5}$/`, which stays below the Api's limit of 1,000,000. `set(change)` writes `{ ...state, page: 1, ...change }`, so any change except one of the page itself returns to page 1. `reset` also returns to page 1 and keeps the sort.
- [ ] **Step 4: Run** `npx vitest run --dir src list-state` and `npm run typecheck`. Expected: pass.
- [ ] **Step 5: Commit** `feat(web): keep the page of a list in the address`.

---

### Task 2: Run a paged query from the list's state

**Files:**
- Create: `src/web/src/lib/paged-list.ts`, `src/web/src/hooks/use-paged-list.ts`
- Modify: `src/web/e2e/fixtures.ts`
- Test: `src/web/src/lib/paged-list.test.ts`

**Interfaces:**
- Consumes: Task 1.
- Produces:

```ts
// lib/paged-list.ts
export const PAGE_SIZE = 25
/** Queries that answer with `items`, `total` and `counts`. */
export type PagedQueryName = { [N in QueryName]: QueryResult<N> extends { items: unknown[]; total: unknown; counts: unknown } ? N : never }[QueryName]
export type PagedRow<N extends PagedQueryName> = QueryResult<N>['items'][number]
/** A filter of the query: its id is an input field, and its options are that field's values. */
export type PagedFilter<N extends PagedQueryName> = …
/** Column id to the query's name for that sort. Only these columns can be sorted. */
export type PagedSorts<N extends PagedQueryName> = Record<string, NonNullable<QueryInput<N>['sort']>>
export type LoadedPage<T> = { items: T[]; total: number; counts: Record<string, Record<string, number>>; page: number; filtered: boolean }

export function toPageInput(state: ListState, filters: FilterChoice[], sorts: Record<string, string>): PageInput
export function lastPage(total: number): number
export function rangeText(page: Pick<LoadedPage<unknown>, 'items' | 'total' | 'page'>): string

// hooks/use-paged-list.ts. `filters` and `sorts` keep their reference (module scope).
export function usePagedList<N extends PagedQueryName>(options: {
  query: N
  queryKey: string
  filters: PagedFilter<N>[]
  sorts: PagedSorts<N>
}): { state: ListState; set: …; reset: () => void; answer: UseQueryResult<Result<LoadedPage<PagedRow<N>>>> }

// e2e/fixtures.ts
onQuery<N extends QueryName>(name: N, result: QueryResult<N> | ((input: QueryInput<N>) => QueryResult<N>), options?: { delayMs?: number }): void
/** The body of every request for this query so far. */
inputs<N extends QueryName>(name: N): QueryInput<N>[]
```

- [ ] **Step 1: Write the failing tests:**

```ts
const filters = [{ id: 'status', label: 'Status', options: [{ value: 'active', label: 'Active' }] }]
const sorts = { openTaskCount: 'open_task_count' }

it('asks for a page of 25 with counts, and leaves the rest to the server', () => {
  expect(toPageInput({ search: ' ', filters: {}, page: 1 }, filters, sorts)).toEqual({ page: 1, pageSize: 25, includeCounts: true })
})
it('passes the search trimmed, the filters, and the sort under the name the server knows', () => {
  const state = { search: ' por ', filters: { status: ['active'] }, sort: { id: 'openTaskCount', desc: true }, page: 3 }
  expect(toPageInput(state, filters, sorts)).toEqual({
    page: 3, pageSize: 25, includeCounts: true, search: 'por', status: ['active'], sort: 'open_task_count', descending: true,
  })
})
it.each([[0, 1], [1, 1], [25, 1], [26, 2], [120, 5]])('%i rows end on page %i', (total, page) => expect(lastPage(total)).toBe(page))
it('says which rows are shown', () => {
  expect(rangeText({ items: Array(25), total: 120, page: 2 })).toBe('26–50 of 120')
  expect(rangeText({ items: Array(20), total: 120, page: 5 })).toBe('101–120 of 120')
  expect(rangeText({ items: [], total: 0, page: 1 })).toBe('0 of 0')
})
```

- [ ] **Step 2: Run** `npx vitest run --dir src paged-list`. Expected: FAIL, the module does not exist.
- [ ] **Step 3: Implement `paged-list.ts`**, then the two additions to the mock Api.
- [ ] **Step 4: Implement `usePagedList`:**
  - Settings for `useListState`: `{ filters, sortable: Object.keys(sorts), paged: true }`, memoised.
  - Only the search waits: `toPageInput({ ...state, search: useDebouncedValue(state.search) }, …)`.
  - `useQuery` with key `[queryKey, input]` and `placeholderData: keepPreviousData`. The query function turns the answer into a `LoadedPage`: `page` from the input, `filtered` from whether the input has a search or a filter, `total` and every count through `Number`, because the generated type allows strings.
  - An effect: when the answer has data, is not a placeholder, and `state.page > lastPage(total)`, call `set({ page: lastPage(total) })`.
  - The one cast from strings to the query's own input type is here, with a comment.
- [ ] **Step 5: Run** `npx vitest run --dir src`, `npm run typecheck` and `npm run lint`. Expected: pass. Task 3's browser tests cover the hook itself.
- [ ] **Step 6: Commit** `feat(web): run a paged query from what a list shows`.

---

### Task 3: `<PagedListView>`, and Users on it

**Files:**
- Create: `src/web/src/components/paged-list-view.tsx`, `src/web/src/components/pager.tsx`, `src/web/src/hooks/use-hidden-columns.ts`
- Modify: `src/web/src/components/data-table.tsx`, `list-toolbar.tsx`, `list-view.tsx`, `src/web/src/pages/users-page.tsx`
- Test: create `src/web/e2e/paged-lists.spec.ts`; modify `src/web/e2e/lists.spec.ts`, `accessibility.spec.ts`

**Interfaces:**
- Consumes: Tasks 1 and 2.
- Produces:

```tsx
<PagedListView<'list_users'>
  id="users" noun="users" searchLabel="Search users"
  query="list_users" queryKey="users"
  columns={columns} filters={filters} sorts={{ name: 'name' }} // all at module scope
  empty={<EmptyState … />}
/>
<Pager page={2} last={5} onPage={(page) => …} /> // <nav aria-label="Pages">; renders nothing when last is 1
// DataTable: sortedByServer?: boolean → TanStack's manualSorting
// ListToolbar: `shown` and `total` become `summary: string`; new `maxSearch?: number` → the input's maxLength
// use-hidden-columns.ts
export function useHiddenColumns(id: string, columns: { id: string; label: string }[]): [string[], (hidden: string[]) => void]
```

- [ ] **Step 1: Write the failing browser tests** in `paged-lists.spec.ts`. The mock answers from 60 users, `user 01` to `user 60`, by `page` and `pageSize`, with `counts: { role: { admin: 1, member: 59, viewer: 0, none: 4 } }`:

```ts
test('pages through the list and keeps the page after a reload')
  // status "1–25 of 60", "Page 1 of 3". Next: first cell "user 26", URL ?page=2, status "26–50 of 60". Reload: still "user 26".
test('keeps focus on Next at the last page')
  // Next twice: "Page 3 of 3", Next is focused and has aria-disabled="true"; pressing Enter leaves inputs('list_users') unchanged.
test('starts the next page at its top on a phone')
  // viewport `phone`, press Next: the search box is in the viewport (toBeInViewport).
test('returns to the first page when the search, a filter or the sort changes')
  // from ?page=3, three times: fill the search, tick "Member 59", press the Name header. The URL has no page; the last input has page 1.
test('sends the filter and shows the counts of the server')
  // Role shows "Admin 1", "Viewer 0", "No role 4". Tick "No role 4": last input role is ['none'], URL role=none.
test('sends the sort and keeps the order of the server')
  // The mock answers ['b', 'a', 'C']. Header: last input sort 'name', descending false; the cells stay ['b', 'a', 'C'].
test('sends one request for a word typed at once')
  // pressSequentially('user', { delay: 20 }): the inputs after the first load have exactly one distinct search, 'user'.
test('goes to the last page when the page no longer exists')
  // at ?page=3, connected(), the mock now has 50 users, change('User', id): URL ?page=2, "Page 2 of 2".
test('keeps the search when it matches nothing, and does not flash the empty list on the way back')
  // Search 'zzz': "No users match". Slow the next answer by 1000 ms, press "Clear filters": the search is focused,
  // "No users yet" has count 0 while loading, then the rows return.
test('keeps the search box when the server stops answering')
  // failQuery('list_users', 0), type 'a': "Could not reach the server" shows, and the search box is visible, focused and has 'a'.
test('shows the empty state without a toolbar when there are no users')
  // total 0: "No users yet", no searchbox, no "Pages" navigation.
```

- [ ] **Step 2: Run** `npx playwright test paged-lists`. Expected: FAIL.
- [ ] **Step 3: Implement `useHiddenColumns` and `<Pager>`, and change `DataTable` and `ListToolbar`.** `<ListView>` passes `` summary={`${shown.length} of ${rows.length}`} ``. `<Pager>`'s buttons are shadcn `outline`, size `sm`, with `aria-disabled` and `aria-disabled:opacity-50`, and do nothing when disabled.
- [ ] **Step 4: Implement `<PagedListView>`** with these rules:
  - Call the state's filter check `isFiltered(state)`, and `loaded` the answer's data when it is not a problem.
  - The toolbar is left out when `!isFiltered(state)` and there is no `loaded` and no error yet, or when `loaded.total === 0 && !loaded.filtered`.
  - Below it, `<QueryView>` with `<ListSkeleton>`. Its content: `empty` when `total` is 0 and not `filtered`; "No {noun} match" with "Clear filters" when `total` is 0 and `filtered`; otherwise the table and the pager.
  - The table gets `stale={answer.isPlaceholderData}` and `sortedByServer`. A column without an entry in `sorts` gets `enableSorting: false`, memoised.
  - The toolbar's options take their counts from `loaded.counts[filter.id]`; without an answer they show none. `summary` is `rangeText(loaded)`, or an empty string.
  - `<Pager page={state.page} last={lastPage(loaded.total)}>`. After its `onPage`, scroll the list's outer element into view with `block: 'start'` when its top is above the viewport.
  - "Clear filters" and "Reset" move focus to the search box, as in `<ListView>`.
- [ ] **Step 5: Move Users to it.** `searchIn`, `valuesOf` and `useQuery` go away. The "No role" option keeps the value `none`, which the Api now knows.
- [ ] **Step 6: Move the tests of `<ListView>` that used Users to Rules**, because Users no longer filters in the browser: "filters by the options", "keeps search, filters and sort after a reload", "says that nothing matches", "sorts ascending, descending and back", "works with the keyboard", "fits a phone". Use the two rules already in `lists.spec.ts` as a shared constant, plus a third that is `hard`. Every assertion stays, with the values of Rules. In `accessibility.spec.ts`, the Users case answers with `total: 60`, so the pager is checked in both themes.
- [ ] **Step 7: Run** `npx playwright test paged-lists lists accessibility states dialogs shell`, `npm run test`, `npm run typecheck`, `npm run lint`. Expected: pass.
- [ ] **Step 8: Commit** `feat(web): page, search, filter and sort users on the server`.

---

### Task 4: Projects

**Files:**
- Modify: `src/web/src/pages/projects-page.tsx`
- Test: `src/web/e2e/projects.spec.ts`

**Interfaces:**
- Consumes: `<PagedListView>` from Task 3.

- [ ] **Step 1: Write the failing tests:**

```ts
test('leads back to the page of the list the project was opened from')
  // 60 projects, /?page=3&status=active, open the first, breadcrumb "Projects": URL is /?page=3&status=active.
test('sorts by a computed column on the server')
  // Press the "Open" header twice: URL sort=-openTaskCount; the last input has sort 'open_task_count', descending true.
```

  "filters the list by status from the address" now asserts that the first input has `status: ['active']`; its mock answers with Alpha only.
- [ ] **Step 2: Run** `npx playwright test projects`. Expected: the new tests fail.
- [ ] **Step 3: Move the page to `<PagedListView>`** with `query="list_projects"`, `queryKey="projects"` and `sorts={{ name: 'name', status: 'status', taskCount: 'task_count', openTaskCount: 'open_task_count' }}`. The empty state and its text stay.
- [ ] **Step 4: Run** `npx playwright test projects` and `npm run typecheck`. Expected: pass.
- [ ] **Step 5: Commit** `feat(web): page, search, filter and sort projects on the server`.

---

### Task 5: Documents and the final check

**Files:**
- Modify: `AGENTS.md` ("Frontend rules"), `.claude/skills/frontend-feature/SKILL.md`, `.claude/skills/add-action/SKILL.md`, `.claude/skills/remove-example/SKILL.md`, `docs/superpowers/specs/2026-12-21-server-side-lists-design.md`

- [ ] **Step 1: `frontend-feature`:** remove the paragraph "Paged lists are not finished in the web app". Section 4 says how to choose (a query that answers with `Page<…>` uses `<PagedListView>`, one that loads in full uses `<ListView>`) and shows one example of each: Projects for the paged one, Rules for the full one. Fix the example in section 3, which must be a full list. Say that `sorts` names the sortable columns, and that a test mocks a paged query with `pageOf(rows)` or a function of the input.
- [ ] **Step 2: The other documents.** `AGENTS.md`: the "Lists use" line names both components and which queries need which. `add-action`: where it points to the web page, name `<PagedListView>`. `remove-example`: its text still holds, and `paged-lists.spec.ts` stays, because it uses Users. Spec: status "built", and "server mode" under "The web part" becomes `<PagedListView>`.
- [ ] **Step 3: Run** `scripts/verify.sh`. Expected: `VERIFY OK`.
- [ ] **Step 4: Try it** with the AppHost and at least 30 projects: page, search, sort by "Open", archive a project from page 2, and create one in a second browser window while page 2 is open. Stop the AppHost, and remove only the volume it created.
- [ ] **Step 5: Commit** `docs: describe paged lists in the web app`.

## Not in This Plan

- **The command menu.** It does not exist yet. The thread that builds it knows that it must search `list_projects` on the server.
- Prefetching the next page, a choice of page size, and jumping to a page number.
