# Shared UX Base, Part 3: Motion and Focus Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A change by another user or an agent is noticed in a list, content arrives calmly, reduced motion is respected, and keyboard focus is never lost or put on the wrong button.

**Architecture:** A pure function compares two answers to the same question and names the rows that changed. A hook keeps those marks for two seconds, and `<DataTable>` tints the marked rows. `<QueryView>` fades its content in only after its skeleton was on screen. A second hook, used by both list components, moves focus when the focused control disappears.

**Tech Stack:** React 19, TanStack Query 5, Tailwind v4 with tw-animate-css, shadcn/ui, Vitest, Playwright.

**Spec:** `docs/superpowers/specs/2026-12-21-shared-ux-base-design.md`, section "Motion" and the leftovers of part 2. The user dropped the section "Command menu" on 2026-12-22; Task 1 records that.

**Branch:** `feat/ux-base-motion`, from `main`.

## Global Constraints

- Run npm commands from `src/web`. This worktree has no `node_modules`: run `npm ci` once first.
- No change to the Api, `openapi.json` or `schema.d.ts`. No new package.
- Never edit `src/web/src/components/ui/`. Tailwind semantic tokens only. The one rule for reduced motion in `index.css` is the only custom CSS, as the spec asks.
- Motion takes 100 to 200 ms, ease-out, and uses only opacity and transform. shadcn's own open and close animations stay, and so does the sidebar's 200 ms.
- Text keeps a contrast of at least 4.5:1 in both themes, also on a highlighted row.
- The first load, sorting, filtering, searching and paging never highlight a row.
- Framework browser tests use Users, Rules and Webhooks. Only `projects.spec.ts` uses the Projects example.
- ESLint's `react-hooks` rules are on. Compare with the previous value while rendering, as `use-settled-state.ts` does, not with a ref read during render or a synchronous `setState` in an effect.

## Decisions Where the Spec Is Open

- **The highlight is `bg-primary/10` for 2 seconds.** The table row already has `transition-colors`, so it fades in and out without a keyframe. Calculated contrast of muted text on it is 4.69:1 in light and 6.81:1 in dark. `/15` would fail in light.
- **Your own change is highlighted too.** The page cannot tell who made a change, and it confirms what you did.
- **The highlight is visual only.** Announcing each live update would interrupt a screen reader all the time.
- **Rows are compared by content, not by reference.** TanStack Query keeps the reference of an unchanged row only while it stays at the same index, so one inserted row would mark every row below it.
- **A row that may only have moved to this page is not marked.** On a paged list, removing a row on page 1 pulls a row in from page 2. New rows at the start of page 2 or later are never marked, and new rows at the end only when the total grew. The cost: a row that was really created exactly there is not marked.
- **A list shown from the cache is a baseline.** Going back to a list highlights what changed since the user last saw it.
- **A button press needs no work:** shadcn's `Button` already moves by one pixel.
- **Every review opens with focus on its title**, not only the one of "Add task". `<FormDialog>` does this already, so Enter pressed twice confirms or cancels nothing anywhere.
- **`pending-button.tsx` keeps `gap-[inherit]`.** It takes the gap of the button's size and has no token that does the same.

## Review Focus

1. **Many changes at once, or one right after another:** each row fades 2 seconds after its own change, and an earlier row does not stay lit because of a later one. Test in Task 2.
2. **Someone deletes a row on page 1:** the row that slides in at the bottom is not marked as new. Test in Task 2.
3. **Clearing a filter, or going to another page and back, just after a change:** the rows that come back are not marked. Test in Task 3.
4. **A slow first load, then a refetch:** content fades in once, and never again on a refetch, so a page does not blink with every live update. Test in Task 4.
5. **A live update removes something while focus is elsewhere,** such as in the search box or an open dialog: focus stays where it is. Test in Task 6.

## File Structure

| File | Responsibility |
|---|---|
| `src/web/src/lib/changed-rows.ts` | New. Pure: which rows of an answer changed since the previous one |
| `src/web/src/hooks/use-row-marks.ts` | New. Keeps the ids of changed rows for 2 seconds |
| `src/web/src/hooks/use-keep-focus.ts` | New. Moves focus when the focused control inside a list is gone |
| `src/web/src/lib/paged-list.ts` | `LoadedPage` also says which question it answers |
| `src/web/src/components/data-table.tsx` | New prop `marked` |
| `src/web/src/components/list-view.tsx`, `paged-list-view.tsx` | Use both hooks |
| `src/web/src/components/query-view.tsx` | The fade after a skeleton |
| `src/web/src/components/preview-confirm-dialog.tsx` | Focus on the title when it opens |
| `src/web/src/index.css` | The rule for reduced motion |
| `src/web/e2e/motion.spec.ts` | New. Highlight, fade and reduced motion |

---

### Task 1: Record the decision and clean up

**Files:**
- Modify: `docs/superpowers/specs/2026-12-21-shared-ux-base-design.md`, `docs/superpowers/specs/2026-12-21-server-side-lists-design.md`
- Modify: `.claude/skills/frontend-feature/SKILL.md` (section 5), `AGENTS.md` ("Frontend rules")
- Delete: `src/web/src/hooks/use-debounced-value.ts`

- [ ] **Step 1: Specs.** In the UX spec, put this line first under "## Command menu": `Dropped on 2026-12-22 (user). Not built, and neither is ?create=1. If it comes back, it must search records on the server as the user types, because lists are paged.` Remove the menu from the lines on `nav.ts` and the top bar, the first sentence of the Motion line "The command menu opens without animation", and "commands" from the line on permissions and from "Testing". Name part 3 "Motion and focus". In the server-side lists spec, say in the status line and in both mentions of the command menu that it was dropped.
- [ ] **Step 2: Skill.** In the `ActionMenu` example, `ProjectActions` gets the list's search and the first item becomes `{ label: 'Open', icon: ArrowRightIcon, to: …, state: { listSearch: search } }`, with `const { search } = useLocation()`, matching what `src/web/src/pages/projects-page.tsx` does. Copy the form used there if it differs.
- [ ] **Step 3: AGENTS.md.** Add to the `<PageHeader>` rule: `The "not found", "no access" and "no answer" states of a record page have none: <EmptyState level={1}> holds the <h1> there.`
- [ ] **Step 4: Delete the unused hook.** Run `grep -rn "useDebouncedValue\|use-debounced-value" src/web/src src/web/e2e .claude AGENTS.md`. Expected: only the definition. Then `git rm` it.
- [ ] **Step 5: Check.** `scripts/verify.sh web` prints `STAGE OK`. `scripts/verify.sh api` prints `STAGE OK`; it checks the paths named in `AGENTS.md` and the skills.
- [ ] **Step 6: Commit** in two parts: `docs(web): drop the command menu and correct the UX guidance`, then `refactor(web): remove an unused hook`.

### Task 2: Which rows changed

**Files:**
- Create: `src/web/src/lib/changed-rows.ts`, `src/web/src/hooks/use-row-marks.ts`
- Test: `src/web/src/lib/changed-rows.test.ts`

**Interfaces:**

```ts
// changed-rows.ts
export type Answer<T extends { id: string }> = {
  /** What was asked. Only two answers to the same question can be compared. */
  question: string
  rows: T[]
  /** For one page of a longer list. */
  paging?: { page: number; total: number }
}
/** Ids of the rows in `after` that changed or appeared since `before`. */
export function changedRows<T extends { id: string }>(before: Answer<T>, after: Answer<T>): string[]

// use-row-marks.ts
/** The rows to highlight. `answer` is undefined until there is one. */
export function useRowMarks<T extends { id: string }>(answer: Answer<T> | undefined): ReadonlySet<string>
```

- [ ] **Step 1: Write the failing tests** with `const row = (id: string, name = id) => ({ id, name })`, one `it` each:

| Name | `before` → `after` | Result |
|---|---|---|
| marks a row whose content changed | `a, b` → `a, b(name: 'x')` | `['b']` |
| marks only the row that was inserted | `a, b` → `new, a, b` | `['new']` |
| marks nothing for the same content in new objects | `a, b` → copies | `[]` |
| marks nothing when a row is removed | `a, b` → `b` | `[]` |
| marks nothing when only the order changed | `a, b` → `b, a` | `[]` |
| marks nothing for another question | `q1: a` → `q2: b` | `[]` |
| marks the first row of a list that was empty | none → `a` | `['a']` |
| skips a row pulled in from the next page | page 1, total 3: `a, b` → page 1, total 2: `b, c` | `[]` |
| marks a row added at the end of a page | page 1, total 1: `a` → page 1, total 2: `a, b` | `['b']` |
| skips a row pushed in from the page before | page 2, total 4: `c, d` → page 2, total 5: `b, c` | `[]` |
| marks a changed row on any page | page 2: `c` → page 2: `c(name: 'x')` | `['c']` |

- [ ] **Step 2:** `npm run test -- changed-rows`. Expected: FAIL, the module does not exist.
- [ ] **Step 3: Implement `changedRows`.** Compare a row by `JSON.stringify`; both sides come from the same serializer, so the key order is the same. For `paging`, "the start" is the run of new rows before the first known row, and "the end" is the run after the last known one. When no row of a page is known, treat all of them as the start on page 2 or later, and as the end on page 1.
- [ ] **Step 4:** Run it again. Expected: PASS, 11 tests.
- [ ] **Step 5: Implement `useRowMarks`.** State: the previous answer, and a list of batches `{ key: number; ids: string[] }`. While rendering, when `answer` differs from the previous one by question, rows or total: a new question clears the batches; otherwise a non-empty `changedRows` appends a batch. An effect on the newest batch key starts `setTimeout(() => remove that batch, MARK_MS)` with `MARK_MS = 2000`, and has **no** cleanup: cancelling it when the next batch arrives would leave the earlier rows lit. Removing a batch twice does nothing, so strict mode is fine. An `undefined` answer changes nothing. Compare `rows` by reference and memoize the returned set, so an unchanged answer costs nothing.
- [ ] **Step 6:** `npm run typecheck && npm run lint`. Expected: no output from either. Commit `feat(web): find the rows that changed between two answers`.

The hook is tested in Task 3, in a browser, because the repository has no React unit tests.

### Task 3: Highlight changed rows

**Files:**
- Modify: `src/web/src/components/data-table.tsx`, `list-view.tsx`, `paged-list-view.tsx`, `src/web/src/lib/paged-list.ts`, `src/web/src/pages/project-detail-page.tsx`
- Test: `src/web/src/lib/paged-list.test.ts`, `src/web/e2e/motion.spec.ts`, `src/web/e2e/projects.spec.ts`

**Interfaces:**
- Consumes: `useRowMarks`, `Answer` from Task 2.
- Produces: `DataTable` prop `marked?: ReadonlySet<string>`; a marked row has `data-marked` and `bg-primary/10`. `LoadedPage.question: string`.

- [ ] **Step 1: Write the failing tests.** In `paged-list.test.ts`: `toLoadedPage(…).question` is equal for equal inputs and differs for another page, search, filter or sort. In `motion.spec.ts`, with `const marked = (page: Page) => page.locator('tr[data-marked]')`. Each test that sends a change first waits as `states.spec.ts` does: `await api.connected()`, then poll `api.queried(name)` to be 2.
  - `highlights a user that another user changed, then lets it fade`: bob and carol; bob gets role `admin`; `api.change('User', bob.id)`. `marked` has count 1 and contains `bob`, and later count 0.
  - `highlights only the new row`: a webhook is added in front of two others. `marked` has count 1 and contains the new URL.
  - `does not highlight the first load, a sort, a filter or a search`: on Rules, after each of these `marked` has count 0. Record it in the page with a `MutationObserver` that looks for `[data-marked]`, as `states.spec.ts` does for skeletons, because a check from outside can miss it.
  - `does not highlight rows again when a filter is cleared`: on Rules, one rule changes; wait for its mark and then for `marked` to be 0; filter so it is hidden, start the observer, clear the filter. The observer saw nothing.
  - `does not highlight the rows of another page`: on Users with 60 people, start the observer after the first rows, press Next, then Previous. It saw nothing.
  - `lets each row fade by its own change`: bob changes; once he is marked, carol changes about a second later. There is a moment when only carol is marked. Record the sets of marked rows with the observer and assert that `['carol']` is among them.
  - `a highlighted row is readable in {light, dark}`: with `page.clock.install()` before `goto`, so that the mark stays; after the change, `expect(marked).toHaveCount(1)` and `expectAccessible(page)`. If a stopped clock also stops the change stream, use `page.clock.pauseAt` right after the mark appears.
  - In `projects.spec.ts`, `highlights a task that someone else completed`: `get_project` answers with the task done; one marked row contains `Write it down`.
- [ ] **Step 2:** `npm run test -- paged-list && npm run test:e2e -- motion projects`. Expected: the new tests that wait for a mark fail with count 0, and the one on `question` fails. Tests that expect no mark pass already; Step 5 proves them.
- [ ] **Step 3: Implement.** `question` is `JSON.stringify(input)`. `<ListView>` calls `useRowMarks({ question: '', rows })` with **all** its rows, before the search and filters, and before its early return. `<PagedListView>` passes the loaded page with `paging: { page, total }`. Memoize what is passed. Give the tasks' `<ListView>` on the project page `key={id}`, so the tasks of another project are never compared.
- [ ] **Step 4:** Run the tests again. Expected: PASS.
- [ ] **Step 5: Prove the tests that expect no mark.** Pass `shown` instead of `rows` in `<ListView>` and a constant `question` without `paging` in `<PagedListView>`, and run `npm run test:e2e -- motion`. Expected: the filter test and the page test fail. Undo both.
- [ ] **Step 6: Commit** `feat(web): highlight a row that changed while the page is open`.

### Task 4: Fade content in after a skeleton

**Files:**
- Modify: `src/web/src/components/query-view.tsx`
- Test: `src/web/e2e/motion.spec.ts`

- [ ] **Step 1: Write the failing tests.** Count `animationstart` events of `[data-slot="query-content"]` in the page through `page.addInitScript`; the event bubbles, so check `event.target`.
  - `fades content in after a skeleton, once`: `list_users` takes 1000 ms. After the rows show, the count is 1. Send a change, wait for the refetch, and it is still 1.
  - `does not fade a quick answer or a cached page`: no delay; open Users, go to Rules and back through the sidebar. The count is 0.
- [ ] **Step 2:** `npm run test:e2e -- motion`. Expected: the first fails with 0.
- [ ] **Step 3: Implement.** Move `late` from `Pending` up into `QueryView`, where it outlives the skeleton. It turns true 300 ms after the query has neither data nor an error, and false again when a new wait starts. The data branch renders one wrapper that is always there, so nothing remounts: `<div data-slot="query-content" className={cn('flex flex-col gap-3', late && 'animate-in duration-200 ease-out fade-in')}>`, around both `<LoadError>` and the children. Problems and empty states of `<QueryView>` do not fade.
- [ ] **Step 4:** `npm run test:e2e -- motion states lists paged-lists projects`. Expected: PASS. `states.spec.ts` still shows the skeleton after more than 250 ms.
- [ ] **Step 5: Commit** `feat(web): fade content in after a skeleton`.

### Task 5: Reduced motion

**Files:**
- Modify: `src/web/src/index.css`
- Test: `src/web/e2e/motion.spec.ts`

- [ ] **Step 1: Write the failing test** `switches movement off, and keeps the highlight, with reduced motion`, with `test.use({ contextOptions: { reducedMotion: 'reduce' } })` in its own `describe`. Open a grant dialog on Users: the computed `animationDuration` of `[data-slot="dialog-content"]` is at most `0.001` seconds, and Escape still closes it. Then a change to bob gives one marked row whose computed `backgroundColor` differs from that of carol's row, and later none.
- [ ] **Step 2:** `npm run test:e2e -- motion`. Expected: FAIL on the duration.
- [ ] **Step 3: Implement** at the end of `index.css`. Not `animation: none`: Radix waits for the end of an animation before it removes a dialog.

```css
/* Movement off for who asks for it. Short instead of none, so that whatever waits for the end still gets it. */
@media (prefers-reduced-motion: reduce) {
  *, ::before, ::after {
    animation-duration: 0.01ms !important;
    animation-iteration-count: 1 !important;
    transition-duration: 0.01ms !important;
  }
}
```

- [ ] **Step 4:** Run it again. Expected: PASS.
- [ ] **Step 5: Commit** `feat(web): switch movement off with reduced motion`.

### Task 6: Focus

**Files:**
- Create: `src/web/src/hooks/use-keep-focus.ts`
- Modify: `src/web/src/components/list-view.tsx`, `paged-list-view.tsx`, `preview-confirm-dialog.tsx`
- Test: `src/web/e2e/dialogs.spec.ts`, `lists.spec.ts`, `paged-lists.spec.ts`

**Interfaces:**
- Consumes: `recoverFocus`, `FOCUS_FALLBACK` from `src/web/src/lib/focus.ts`.
- Produces: `useKeepFocus(list: RefObject<HTMLElement | null>): { onFocus: FocusEventHandler; onBlur: FocusEventHandler }`, spread on the list's outer `<div tabIndex={-1}>`.

- [ ] **Step 1: Write the failing tests.**
  - `dialogs.spec.ts`, `does nothing when Enter is pressed twice on a menu item`: open the menu of bob, focus "Grant Viewer", press Enter twice. The dialog is visible, its heading has focus, and `api.calls` holds only the preview.
  - `lists.spec.ts`, `moves focus to the list when a row with focus is removed`: two webhooks; focus the menu button of the first; it is removed by a live update. `[data-focus-fallback]` has focus.
  - `lists.spec.ts`, `moves focus to the page when the last row is removed`: one webhook, removed the same way. `main` has focus.
  - `lists.spec.ts`, `leaves focus in the search box when a row is removed`: focus the row's button, then the search box, then remove the row. The search box has focus.
  - `paged-lists.spec.ts`, `keeps focus in the list when the next page fails`: focus Next, `api.failQuery('list_users', 0)`, press Enter. After "Could not reach the server" shows, `document.activeElement` is not `BODY`, and one Tab or more reaches "Try again".
- [ ] **Step 2:** `npm run test:e2e -- dialogs lists`. Expected: the first fails because Cancel had focus and the dialog closed; those that remove a focused control fail with focus on the body. The search box test passes already.
- [ ] **Step 3: Implement the dialog.** `<DialogTitle ref={heading} tabIndex={-1} className="outline-none">` as in `form-dialog.tsx`, and `onOpenAutoFocus` on `<DialogContent>` that prevents the default and focuses the title.
- [ ] **Step 4: Implement `useKeepFocus`.** `onFocus` stores the event's target in a ref; `onBlur` clears it. React sends no blur for an element it removes, which is what tells the two apart. An effect after every render: when the stored element is no longer connected, clear it and call `recoverFocus` with the `[data-focus-fallback]` inside the list, or else the list. An effect cleanup on unmount calls `recoverFocus(null)` when the stored element is gone; delay it with `setTimeout`, as `app-sidebar.tsx` does, so that focus moved by a navigation wins. `recoverFocus` already leaves focus alone when it is somewhere useful. Focus events of a menu or dialog opened from a row also bubble here through React; that is right, because they go away with the row.
- [ ] **Step 5:** `npm run test:e2e`. Expected: PASS, all files. A test that relied on Cancel having focus first is changed to expect the title.
- [ ] **Step 6: Commit** in two parts: `fix(web): open a review with focus on its title`, then `fix(web): keep focus in a list when the focused control goes away`.

### Task 7: Document and verify

**Files:**
- Modify: `AGENTS.md` ("Frontend rules"), `.claude/skills/frontend-feature/SKILL.md`

- [ ] **Step 1: AGENTS.md**, one bullet: motion takes 100 to 200 ms, ease-out, opacity and transform only; `<QueryView>` fades content in and the lists highlight changed rows, so a page adds neither; `index.css` switches movement off for reduced motion.
- [ ] **Step 2: Skill.** Section 3: the fade. Section 4, "Both": rows that change while the page is open are highlighted by their content, so a row must not hold a value that differs on every request, such as "seconds ago"; a `<ListView>` of a record's children gets `key={id}`. Section 6: a review opens with focus on its title.
- [ ] **Step 3: Look at it.** Run the AppHost and check in both themes: a change made with `curl -H 'X-Dev-User: bob'` highlights the row; the same at phone width, where rows are cards; and the page with reduced motion on in the browser. Report what was seen, or say that it was not done.
- [ ] **Step 4:** `scripts/verify.sh` without arguments prints `VERIFY OK`.
- [ ] **Step 5: Commit** `docs(web): describe motion and row highlights`.

## Left out

- The command menu and `?create=1` (user, 2026-12-22).
- The history panel and the deliveries sheet do not fade or highlight: neither uses `<QueryView>` or `<ListView>`.
