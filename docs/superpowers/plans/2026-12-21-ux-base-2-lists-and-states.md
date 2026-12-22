# UX Base, Part 2: Lists and States Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every list can be searched, filtered, sorted and trimmed to the columns you want; every row has one actions menu; create and edit are one dialog with a review step; and loading, empty and error states look the same everywhere.

**Architecture:** List logic is plain functions in `src/web/src/lib/list-state.ts`, with the URL as its store. `<ListToolbar>` and `<DataTable>` only show state and rows, so a server-paged list can feed them later; `<ListView>` joins them for lists that are loaded in full. The preview logic moves out of `PreviewConfirmDialog` into one shared hook and view, used by that dialog and by the new two-step `<FormDialog>`.

**Tech Stack:** React 19, react-router 8, TanStack Query and Table v9, Tailwind v4, shadcn/ui (`radix-nova`), Vitest, Playwright, axe.

**Spec:** `docs/superpowers/specs/2026-12-21-shared-ux-base-design.md`, sections "Lists", "Row and page actions", "Create and edit dialogs", "Loading, empty and error states", "Tooltips", "The pages", and "Delivery" item 2.

The branch is `feat/ux-base-lists-and-states`, on top of `t3/shared-ux-base-pages` (part 1). Part 3, "Command menu and motion", gets its own plan.

## Global Constraints

- Run every npm and shadcn command from `src/web`.
- Only shadcn components, added with `npx shadcn@latest add <name>`. Never edit files in `src/web/src/components/ui/`, and never let `add` overwrite one: check `git status` after each `add`.
- Tailwind semantic tokens only. No custom CSS.
- No change to the Api or to `openapi.json`.
- Every mutation is previewed and confirmed. One place holds the preview, token, stale and rule handling.
- Existing links such as `/?status=active` and `/rules?search=x` keep working.
- Search and filters change the URL with `replace`, and never drop a parameter or router state they do not own.
- Every icon-only button has an `aria-label` and a tooltip. A button that repeats per row names its row.
- Below `md`, rows stay cards and sorting stays available. Nothing scrolls sideways at 375 px.
- Framework browser tests use Rules, Webhooks and Users. Only `projects.spec.ts` uses the Projects example.
- Look up library APIs in Context7 and confirm them in `node_modules` before use. TanStack Table is v9; its own notes are in `node_modules/@tanstack/table-core/skills/`.

## Decisions Where the Spec Is Open

- **List state in memory for a second list on a page** is left out. No page has two lists, so it could not be tested. The hook is the one place to add it.
- **`<ListView>`** is new: all five lists would otherwise repeat the same thirty lines.
- **Rules are searched in the browser** over the same four fields, so all lists behave alike. The `search` input of `list_rules` stays for agents.
- **Users get a filter option "No role"**, because a new user has none and needs one.
- **A menu keeps the dialog it opened** until that dialog closes, even when the item disappears, as "Grant Admin" does once it is granted.

## Review Focus

1. **Filtering tasks on a project page, then using the breadcrumb:** it still leads back to the filtered project list. The router state must survive the URL change. Test in Task 3.
2. **Pressing Enter twice in a form:** the second press must not confirm the change. Focus goes to the review, not to its confirm button. Test in Task 5.
3. **Another user changes or removes a row while its dialog is open:** the dialog stays with the record it was opened for, and focus lands somewhere sensible when it closes. Test in Task 4.
4. **A hand-made or old address,** such as `?status=bogus&sort=nothing&columns=x`: unknown values are ignored and the full list shows. Test in Task 1.
5. **Stored column settings that are broken, or name a column that no longer exists, or a browser that refuses `localStorage`:** the table shows all its columns. Test in Task 1.

## File Structure

| File | Responsibility |
|---|---|
| `src/web/src/lib/list-state.ts` | List state to and from the URL, filtering, option counts, the sort cycle |
| `src/web/src/lib/hidden-columns.ts` | Remembers hidden columns per table |
| `src/web/src/hooks/use-list-state.ts` | Binds list state to the router |
| `src/web/src/components/list-toolbar.tsx` | Search, filter popovers, column menu, reset, "3 of 24" |
| `src/web/src/components/list-view.tsx` | Toolbar, table and empty states for a list loaded in full |
| `src/web/src/components/data-table.tsx` | Rows, headers, cards; controlled sorting and visibility |
| `src/web/src/components/query-view.tsx` | Loading, problem, no answer or content |
| `src/web/src/components/empty-state.tsx` | One layout for empty, not found, no access and no answer |
| `src/web/src/components/skeletons.tsx` | List skeleton from columns, detail skeleton |
| `src/web/src/components/pending-button.tsx` | A button that shows it is working and keeps its width |
| `src/web/src/components/action-preview.tsx` | `useActionPreview` and `<ActionPreview>`: the shared review step |
| `src/web/src/components/preview-confirm-dialog.tsx` | One-step dialog, with a trigger or controlled |
| `src/web/src/components/form-dialog.tsx` | Two steps: form, review |
| `src/web/src/components/text-field.tsx` | Label, input and error of one text value |
| `src/web/src/components/action-menu.tsx` | The `…` menu, which owns the dialogs of its items |
| `src/web/src/components/{history-sheet,webhook-deliveries-sheet}.tsx` | The side panels without a trigger |
| `src/web/src/components/{relative-time,truncated-text}.tsx` | Text with a tooltip |
| `src/web/e2e/{lists,states,dialogs}.spec.ts` | Browser tests on framework pages |

---

### Task 1: List logic

**Files:**
- Create: `src/web/src/lib/list-state.ts`, `src/web/src/lib/hidden-columns.ts`
- Test: `src/web/src/lib/list-state.test.ts`, `src/web/src/lib/hidden-columns.test.ts`

**Interfaces:**
- Produces:

```ts
export type Sort = { id: string; desc: boolean }
export type ListState = { search: string; filters: Record<string, string[]>; sort?: Sort }
export type FilterOption = { value: string; label: string }
export type ListFilter<T> = { id: string; label: string; options: FilterOption[]; valuesOf: (row: T) => readonly string[] }
export type ListConfig<T> = { searchIn: (row: T) => readonly string[]; filters: ListFilter<T>[]; sortable: string[] }

export function readListState<T>(params: URLSearchParams, config: ListConfig<T>): ListState
/** Changes only the parameters it owns: `search`, `sort` and the filter ids. */
export function writeListState<T>(params: URLSearchParams, state: ListState, config: ListConfig<T>): URLSearchParams
export function filterRows<T>(rows: T[], state: ListState, config: ListConfig<T>): T[]
/** How many rows each option would show, given the search and the other filters. */
export function countOptions<T>(rows: T[], state: ListState, config: ListConfig<T>, filterId: string): Record<string, number>
/** Ascending, then descending, then the default order. */
export function nextSort(current: Sort | undefined, id: string): Sort | undefined
export const isFiltered: (state: ListState) => boolean

// hidden-columns.ts: key `columns:<table>` in localStorage, a JSON array of ids
export function readHidden(table: string, hideable: string[]): string[]
export function writeHidden(table: string, hidden: string[]): void
```

- [ ] **Step 1: Write the failing tests** in `list-state.test.ts`, with rows `{ name, status, roles }`

```ts
it('reads search, filters and sort from the address', () => {
  expect(read('search=portal&status=active,archived&sort=-name')).toEqual({
    search: 'portal', filters: { status: ['active', 'archived'] }, sort: { id: 'name', desc: true },
  })
})
it('ignores what it does not know', () => {
  expect(read('status=bogus,active&sort=nothing&columns=x')).toEqual({ search: '', filters: { status: ['active'] }, sort: undefined })
})
it('leaves defaults out and other parameters alone', () => {
  expect(write('tab=2&status=active&sort=name', { search: '', filters: { status: [] } })).toBe('tab=2')
})
it('keeps a space while someone is typing', () => {
  expect(read(write('', { search: 'a ', filters: {} })).search).toBe('a ')
})
it('combines options with or, and filters with and', …)   // status active or archived, and role admin
it('searches every named field, ignoring case and spaces around the text', …)
it('counts an option with the search and the other filters, but not its own filter', …)
it('goes ascending, descending, default', () => {
  expect(nextSort(undefined, 'name')).toEqual({ id: 'name', desc: false })
  expect(nextSort({ id: 'name', desc: false }, 'name')).toEqual({ id: 'name', desc: true })
  expect(nextSort({ id: 'name', desc: true }, 'name')).toBeUndefined()
  expect(nextSort({ id: 'name', desc: true }, 'status')).toEqual({ id: 'status', desc: false })
})
```

  In `hidden-columns.test.ts`, with a fake `localStorage`: a round trip; `'{broken'`, `'"text"'` and `'["gone"]'` all read as `[]`; a `getItem` or `setItem` that throws is ignored.

- [ ] **Step 2: Run** `npx vitest run --dir src list-state hidden-columns`. Expected: FAIL, modules not found.
- [ ] **Step 3: Implement** both files. No React in them. Values are joined with `,` in the order of the options.
- [ ] **Step 4: Run** the same command. Expected: PASS. Then `npm run typecheck && npm run lint`. Expected: exit 0.
- [ ] **Step 5: Commit** `feat(web): add list state that lives in the address`

---

### Task 2: Loading, empty and error states

**Files:**
- Create: `empty-state.tsx`, `skeletons.tsx`, `query-view.tsx`, `pending-button.tsx` in `src/web/src/components/`; `src/web/e2e/states.spec.ts`
- Modify: `load-state.tsx`, `require-permission.tsx`, all five pages and `not-found-page.tsx`, `history-panel.tsx`, `webhook-deliveries-button.tsx`, `webhook-create-dialog.tsx`, `src/web/e2e/fixtures.ts`
- Add: `npx shadcn@latest add empty spinner`

**Interfaces:**
- Produces:

```tsx
<EmptyState icon={LucideIcon} title="No projects yet" description?="…" action?={ReactNode} />
<ListSkeleton columns={DataTableColumn<T>[]} />            // header texts and five rows
<DetailSkeleton />                                          // heading, two fields, a table
<QueryView query={query} skeleton={ReactNode}>{(data: T) => ReactNode}</QueryView>
// query: Pick<UseQueryResult<{ data: T } | { problem: Problem }>, 'data' | 'error' | 'refetch'>
<PendingButton pending={boolean} {...buttonProps} />
```

- `MockApi` gains `onQuery(name, result, { delayMs?: number })` and `failQuery(name, status: number, code: string)`, which answers with ProblemDetails; `status: 0` aborts the request.

- [ ] **Step 1: Write the failing browser tests** in `states.spec.ts`, on the Users page

```ts
test('shows nothing at first, then a skeleton, then the rows', …)   // answer after 2 s: at once no skeleton; within 1 s [data-slot="skeleton"]; then the row
test('shows no skeleton for a quick answer', …)                     // record with a MutationObserver that none was added
test('says loading once to a screen reader', …)                     // exactly one role="status" with text "Loading"; skeleton is aria-hidden
test('offers to try again when the server does not answer', …)      // failQuery status 0; "Try again" after onQuery shows the row
test('keeps the rows when a refetch fails', …)                      // rows, then status 0 and api.change: the alert is above, the row is still there
test('uses one layout for not found, no access and no answer', …)   // each has [data-slot="empty"] and one h1; axe passes
```

- [ ] **Step 2: Run** `npx playwright test states`. Expected: FAIL.
- [ ] **Step 3: Implement.** `QueryView` waits 300 ms before it shows the skeleton. With data, an error shows as `<LoadError>` above it, as today. Without data: no answer, a 404 and a 403 use `<EmptyState>`; any other problem uses `<ProblemAlert>`, because its code and trace id matter. `PendingButton` keeps its text in the layout and the accessible name, under a centred `<Spinner>`.
- [ ] **Step 4: Move the pages** and the two side panels to `QueryView` or `EmptyState`. `Loading` goes when nothing uses it.
- [ ] **Step 5: Run** `npx playwright test` and `npm run typecheck && npm run lint && npm run test`. Expected: all pass.
- [ ] **Step 6: Commit** `feat(web): show loading, empty and error states the same way everywhere`

---

### Task 3: The list toolkit

**Files:**
- Create: `use-list-state.ts`, `list-toolbar.tsx`, `list-view.tsx`, `src/web/e2e/lists.spec.ts`
- Modify: `data-table.tsx`, all five pages, `src/web/e2e/projects.spec.ts`
- Add: `npx shadcn@latest add popover`

**Interfaces:**
- Consumes: everything Task 1 produces; `EmptyState` from Task 2.
- Produces:

```tsx
export type DataTableColumn<T> = ColumnDef<typeof features, T> & { numeric?: boolean }
<DataTable columns data sort={Sort | undefined} onSort={(id: string) => void} hidden={string[]} stale? />   // `emptyText` goes; ListView shows the empty state
export function columnId<T>(column: DataTableColumn<T>): string

useListState<T>(config: ListConfig<T>): { state: ListState; set: (change: Partial<ListState>) => void; reset: () => void }

type ToolbarFilter = { id: string; label: string; options: (FilterOption & { count?: number })[] }   // counts come from outside: the seam for server lists
<ListToolbar searchLabel={string} state set reset filters={ToolbarFilter[]} shown={number} total={number}
             columns={{ id: string; label: string }[]} hidden onHidden />

<ListView id="projects" noun="projects" searchLabel="Search projects" columns rows
          searchIn={(p) => [p.name]} filters?={ListFilter<T>[]} empty={ReactNode} />   // config objects at module scope
```

- [ ] **Step 1: Write the failing browser tests.** In `lists.spec.ts`, on Users with alice (admin), bob (member) and carol (no role):

```ts
test('filters by the options of one filter, and counts them', …)
  // open "Role": Admin 1, Member 1, Viewer 0, No role 1. Tick Member and No role: URL role=member,none; bob and carol; "2 of 3"
test('keeps search, filters and sort after a reload', …)
test('says that nothing matches, and clears the filters', …)      // search "zzz": "No users match"; "Clear filters" shows 3 rows and focus is on the search
test('sorts ascending, descending and back to the default', …)    // aria-sort ascending, descending, absent; URL sort=name, sort=-name, none
test('remembers a hidden column, and never hides the name', …)    // the menu has no "Name"; hide "Roles", reload: no such header
test('works with the keyboard', …)                                // Tab to "Role", Enter, Space ticks, Escape: focus back on "Role"
test('fits a phone', …)                                           // 375 px: toolbar and sort buttons visible, no sideways scroll, axe passes in both themes
test('finds a rule by its id and its source', …)                  // /rules?search=<id>, then the source's reference
```

  In `projects.spec.ts`: `/?status=active` still filters; filtering tasks by "open" on a project page and then following the breadcrumb returns to `/?status=active`; "Tasks" and "Open" cells are right-aligned.

- [ ] **Step 2: Run** `npx playwright test lists projects`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement.** `useListState` calls `setSearchParams(…, { replace: true, state: location.state })`. The table sorts with TanStack from the controlled `sort`; visibility uses `columnVisibilityFeature`. The first column and columns without a header text are never in the column menu. A filter is a `Popover` with a labelled `Checkbox` per option. "3 of 24" is a `role="status"`. Rows are at least 44 px high (`h-11`); `numeric` columns get `text-right tabular-nums` from `md` up.
- [ ] **Step 4: Move the five lists** to `ListView`, with the search fields and filters of the spec's table "The pages". Projects: name; status. Tasks: title; done. Rules: id, statement, owner, source references; strength, in force. Webhooks: URL. Users: name; role, with "No role" as value `none`. `list_projects` and `list_rules` are now loaded in full, so their query keys lose the filter.
- [ ] **Step 5: Run** `npx playwright test` and `npm run typecheck && npm run lint && npm run test`. Expected: all pass.
- [ ] **Step 6: Commit** `feat(web): add search, filters, sorting and columns to every list`

---

### Task 4: Actions menu and controlled dialogs

**Files:**
- Create: `action-preview.tsx`, `action-menu.tsx`, `history-sheet.tsx`, `webhook-deliveries-sheet.tsx`, `src/web/e2e/dialogs.spec.ts`
- Modify: `preview-confirm-dialog.tsx`, `history-button.tsx`, `lib/focus.ts`, the five pages, `src/web/e2e/fixtures.ts`
- Delete: `webhook-deliveries-button.tsx`

**Interfaces:**
- Consumes: `PendingButton`, `QueryView`, `ListView`.
- Produces:

```tsx
export type DialogControl = { open: boolean; onOpenChange: (open: boolean) => void; returnFocus: () => HTMLElement | null }

useActionPreview<N>({ action, input, enabled, title, done, destructive, onExecuted, onDone }): ActionReview   // everything PreviewConfirmDialog holds today, except its open state
<ActionPreview review={ActionReview} />                       // problem, changes, side effects, warnings, rules
<ActionPreviewFooter review={ActionReview} secondary={ReactNode} />   // the confirm button

<PreviewConfirmDialog … trigger={ReactNode} />   or   <PreviewConfirmDialog … control={DialogControl} />     // exactly one, by type
<HistorySheet aggregateType aggregateId filter? label? control={DialogControl} />
<WebhookDeliveriesSheet subscriptionId label control={DialogControl} />

type MenuItem = { label: string; icon?: LucideIcon; destructive?: boolean }
  & ({ to: string; state?: unknown } | { dialog: (control: DialogControl) => ReactNode })
<ActionMenu label="Actions for Alpha" items={(MenuItem | false)[]} />     // renders nothing without items; destructive items last, after a separator
historyItem(props: { aggregateType; aggregateId; filter?; label? }, can): MenuItem | false
```

- `MockApi` gains `onAction(name, { preview?: Partial<PreviewResponse> | Problem, execute?: unknown | Problem })` and `calls: { name: string; phase: 'preview' | 'execute'; body: unknown }[]`. The default preview has one change and a token.

- [ ] **Step 1: Write the failing browser tests** in `dialogs.spec.ts`, on Users and Webhooks

```ts
test('grants a role from the row menu', …)                  // "Actions for bob" > "Grant Admin": preview with { userId, role: 'admin' }; confirm sends the token; toast; focus on the menu button
test('works with the keyboard only', …)                     // Enter, ArrowDown, Enter, Escape: focus back on the menu button after each close
test('keeps its record when the list changes', …)           // dialog for bob is open; the list now lacks bob; api.change: the dialog still says bob; Escape: focus is in the table, not on <body>
test('stays open while it executes', …)                     // slow execute: Escape does nothing; the button is pending and as wide as before
test('previews again when the preview is stale', …)         // execute answers preview.stale: "Re-preview", then success
test('needs a tick and a reason to override a rule', …)     // confirm is disabled until both; execute has acknowledgedRules and reason
test('puts deleting last and offers only what is allowed', …)  // webhooks.read only: no "Delete"; without history.read too: no menu
test('is accessible', …)                                    // open menu, open dialog and open history panel, both themes
```

- [ ] **Step 2: Run** `npx playwright test dialogs`. Expected: FAIL.
- [ ] **Step 3: Split `PreviewConfirmDialog`** into `action-preview.tsx` and the dialog without changing what it does. Run `npx playwright test`; the tests that passed before still pass.
- [ ] **Step 4: Implement the controlled mode, the sheets and `ActionMenu`.** The menu is a non-modal `DropdownMenu`, as the user menu is. It keeps the chosen item's `dialog` function until the dialog has closed. It opens the dialog and prevents the menu's own focus return. `returnFocus` gives the menu button while it is on the page, then the element marked `FOCUS_FALLBACK`, then `<main>`.
- [ ] **Step 5: Move the pages.** Projects: open, archive, history (rename follows in Task 5). Project header: archive, history. Tasks: "Complete" stays visible, history in the menu. Webhooks: deliveries, history, delete. Users: one "Roles" column of badges, and grant or revoke for each entry of `roleNames`, history.
- [ ] **Step 6: Run** `npx playwright test` and `npm run typecheck && npm run lint && npm run test`. Expected: all pass.
- [ ] **Step 7: Commit** `feat(web): put row and page actions in one menu`

---

### Task 5: Two-step dialogs

**Files:**
- Create: `form-dialog.tsx`, `text-field.tsx`
- Modify: `input-action-form.tsx`, `webhook-create-dialog.tsx`, `lib/problem.ts`, `projects-page.tsx`, `project-detail-page.tsx`, `src/web/e2e/{dialogs,projects}.spec.ts`
- Test: `src/web/src/lib/problem.test.ts`

**Interfaces:**
- Consumes: `useActionPreview`, `ActionPreview`, `ActionPreviewFooter`, `DialogControl`.
- Produces:

```tsx
<FormDialog<N, V>
  action title done description? initial={V} toInput={(values: V) => ActionInput<N> | null}   // null: not complete, "Review" is disabled
  trigger={ReactNode} | control={DialogControl} onExecuted?>
  {({ values, set, errors }: FormFields<V>) => ReactNode}     // set(change: Partial<V>); errors: Partial<Record<string, string>>
</FormDialog>
<TextField label value onChange error? placeholder? hideLabel? {...inputProps} />

/** Message per input field of a `validation.failed`; `events[0]` counts as `events`. */
export function fieldErrors(problem: Problem): Record<string, string>     // replaces fieldError
```

- [ ] **Step 1: Write the failing tests.** `problem.test.ts`: two fields, an indexed field, and a problem of another kind gives `{}`. In `dialogs.spec.ts`, on "New webhook":

```ts
test('goes back from the review with the form intact', …)
test('returns to the form on a validation error, with focus on the field', …)   // validation.failed for url: message under it, aria-invalid, focused; typing clears it
test('stays on the review for any other problem', …)                            // webhook.host_not_allowed style code: the alert and "Back"
test('does not confirm when Enter is pressed twice', …)                         // no execute in api.calls; focus is inside the dialog, not on "Create webhook"
test('starts empty after it was closed', …)
test('shows the secret after creating', …)
```

  In `projects.spec.ts`: create a project from the header button; rename from the row menu and from the page menu, starting with the current name; "Add task" still opens at the review, and is empty and focused afterwards.

- [ ] **Step 2: Run** `npx vitest run --dir src problem` and `npx playwright test dialogs projects`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement.** One `Dialog` whose content switches between the steps. The values live in a component inside `DialogContent`, so closing discards them and "Back" does not. On entering the review, focus goes to the dialog's title (`tabIndex={-1}`); on returning, to the first field with an error, or else the first field. The description says "Step 1 of 2" or "Step 2 of 2".
- [ ] **Step 4: Move the pages.** Create project and rename become `FormDialog`s; the inline rename form goes. `WebhookCreateDialog` uses `FormDialog`. `InputActionForm` stays, for "Add task", and uses `TextField`.
- [ ] **Step 5: Run** `npx playwright test` and `npm run typecheck && npm run lint && npm run test`. Expected: all pass.
- [ ] **Step 6: Commit** `feat(web): fill in and review a change in one dialog`

---

### Task 6: Tooltips, documentation and final checks

**Files:**
- Create: `relative-time.tsx`, `truncated-text.tsx`
- Modify: `webhooks-page.tsx`, `webhook-deliveries-sheet.tsx`, `history-entry.tsx`, `src/web/e2e/lists.spec.ts`, `AGENTS.md`, `.claude/skills/{frontend-feature,remove-example,add-access-groups}/SKILL.md`, the spec's status line

**Interfaces:**
- Produces: `<RelativeTime iso={string} now?={number} />` and `<TruncatedText className?>{text}</TruncatedText>`, both focusable, with the full value in a tooltip.

- [ ] **Step 1: Write the failing test** in `lists.spec.ts`: on Webhooks, focusing the URL shows the whole URL in a tooltip, and focusing "Created" shows the exact time.
- [ ] **Step 2: Run** `npx playwright test lists`. Expected: the new test FAILS. Implement, and run again. Expected: PASS.
- [ ] **Step 3: Update the docs.** `AGENTS.md`, "Frontend rules": `ListView`, `ActionMenu`, `FormDialog`, `QueryView`, and "every entity offers its history, in its menu or as a button". `frontend-feature`: sections 3 to 7 describe the new parts, with one example each; the browser test example uses `api.onAction`. `remove-example`: any file or line that changed. `add-access-groups`: the create form uses `FormDialog`, and the team filter is a `ListFilter`. Spec status: "Parts 1 and 2 are implemented; part 3 is not."
- [ ] **Step 4: Run** `scripts/verify.sh api`. Expected: `STAGE OK: api`; it checks the paths in the skills.
- [ ] **Step 5: Try `skill:remove-example`** in a throwaway worktree beside this one, in a script with `set -e` that refuses to run in any other folder. Expected: types, lint, unit and browser tests pass. Remove the worktree.
- [ ] **Step 6: Look at the real app** through the AppHost, light and dark, 375 px and desktop, as administrator, viewer and without a role. Create, rename, archive, add a task, complete it, grant a role, and let a second user change a row while a dialog is open. Stop the AppHost with `TERM`.
- [ ] **Step 7: Run** `scripts/verify.sh`. Expected: `VERIFY OK`.
- [ ] **Step 8: Commit** `docs: describe lists, menus and two-step dialogs`
