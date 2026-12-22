# Shared UX base: design

Date: 2026-12-21. Status: approved. All three parts are implemented, without the command menu.

Items marked **(user)** were decided by the user on 2026-12-21. Items marked **(my call)** were settled by the author and are open to correction.

## Intent

Every page of an app built from this template gets the normal features of a good web app by default: navigation, search, filters, sorting, row actions, tooltips, loading and empty states, and restrained motion **(user)**. Today each page builds its own, and most have none. The look may be redesigned **(user)**.

The readers of this work are the people who use the apps, and the coding agents who add pages. An agent that follows `skill:frontend-feature` should get a complete page without making design decisions.

## Goals

- All five pages use the same shell, list toolkit and states.
- A new list page declares its columns, filters and actions, and gets the rest.
- Everything works with a keyboard, on a 375 px screen, in light and dark, and with reduced motion.
- Server-side paging can be added later without changing how a page declares its columns and filters.

## Non-goals

- Server-side paging, sorting and filtering. A separate thread designs them.
- Bulk actions. Each change needs its own preview and confirmation, so they need their own design.
- Page transitions, a dashboard, saved views, column resizing and reordering, and export.
- Any change to the Api or to an action's contract.
- The rest of phase 2 of `2026-12-18-live-updates-design.md` (query keys, prefetch, `staleTime`).

## Anti-goals

- **A second way to change data.** Every mutation still goes through `PreviewConfirmDialog`.
- **A configuration object that does everything.** A page that needs something unusual must be able to use one part and leave the rest.
- **Motion that costs time.** Nothing waits for an animation before it accepts input.
- **Vital information that is only in a tooltip.** Touch screens do not show them.

## Constraints

- Only shadcn components **(user)**, added with the shadcn CLI. Files in `src/web/src/components/ui/` are never edited, and `add` must not overwrite the ones that are there.
- Tailwind tokens only. The two exceptions in `index.css` are the theme tokens and one reduced-motion rule.
- Permissions still decide which links and buttons show. The Api decides what is allowed.
- `BrowserRouter` keeps `useTransitions={false}`, because inputs are bound to the URL.
- Live updates may refetch at any moment. An open menu, dialog or half-typed form must survive that.

## Approaches

| | Trade-off |
|---|---|
| **1. Shared kit, filtering in the browser.** Chosen **(user)** | Covers every page without an Api change. Lists load in full, so very long ones are slow until server paging arrives |
| 2. Shared kit and server paging together | Handles large lists at once, but changes the MCP contract and delays the visible work |
| 3. A third-party shadcn table kit | A faster start, but its code is ours to maintain, and it needs work for TanStack Table v9 and our phone layout |

Within option 1, the kit is a set of parts that pages compose, not one `<ListPage config>` component **(my call)**. A single component is shorter at first, but every unusual page then adds an option to it.

## Shell

- `src/web/src/lib/nav.ts` lists every top-level page once: path, label, icon, group and permission. The sidebar and the breadcrumbs read it. It replaces `links` in `App.tsx`.
- **Sidebar:** shadcn `Sidebar` with `collapsible="icon"`. Groups: the app's own pages first, then Administration (Webhooks, Users). A collapsed item shows its label in a tooltip. On phones it is a drawer that closes after navigation. Its open state survives a reload.
- **User menu** at the bottom of the sidebar: name, roles, the "Dev sign-in" mark, theme (light, dark, system) and sign out.
- **Top bar:** sidebar toggle and breadcrumbs. On a record page the breadcrumb leads back to the list with its filters, as the "← Projects" link does today.
- **`<PageHeader>`:** title, optional description and the page's main action. It also sets the document title.
- Lists use the full width up to `max-w-7xl`. **(my call)**
- A "Skip to content" link comes first in the tab order. Focus still moves to `<main>` after navigation. There is exactly one `<main>`.
- A user without roles sees the shell without links, and the message that is there today.

## Look

- Neutral surfaces with one blue accent, set through `--primary` and its sidebar counterpart, so an app changes its brand in one place. **(my call: blue)**
- New tokens `--success` and `--warning`. A `<StatusBadge>` shows a coloured dot and the word, never colour alone.
- Text contrast is at least 4.5:1, and focus rings and control borders that carry meaning at least 3:1, in both themes.
- Dark mode works through `next-themes`, which is installed but has no provider today. The default follows the system.
- Numbers are right-aligned with tabular digits. Rows are 44 px high where the content is one line.

## Lists

`DataTable` stays the one table. It is split so that state, controls and rows are separate:

- **`useListState`** holds search, filters and sort. It reads and writes the URL: `search=portal`, `status=active,archived`, `sort=-openTaskCount`. Unknown values are ignored, and defaults are left out. Existing links such as `/?status=active` keep working. A second list on the same page keeps its state in memory instead.
- **`<ListToolbar>`** shows the search field, one popover per filter with a count beside each option, a column menu, "Reset" while anything is active, and "3 of 24". It takes the state and the options, and does not know where the rows come from. This is the seam for server mode.
- **`<DataTable>`** renders the rows and keeps what it does today: rows keyed by id, cards below `md`, explicit roles, the focus fallback.

Rules:

- Filters of one kind combine with "or", different kinds with "and". The count of an option respects the search and the other filters.
- The search field and filters appear only when a page declares them. A page with few rows, such as Users with four people, still shows the search, so that pages do not change shape as data grows. **(my call)**
- Search looks in the fields the page names. Rules must still match id, statement, owner and source, which `list_rules` searches on the server today.
- Hidden columns are remembered per table in `localStorage`. The name column cannot be hidden.
- Clicking a sort header goes through ascending, descending and the default order.
- On phones the toolbar wraps, and sorting stays available.

## Row and page actions

- **`<ActionMenu>`** is the `…` menu for a row or a page header. At most one likely next action stays visible beside it, such as "Complete" on an open task. Destructive items come last and are red.
- `PreviewConfirmDialog` and the history panel gain a controlled mode without a trigger, because a menu item is gone when its dialog opens. The dialog is owned by the row, not by the menu. Focus returns to the menu button, or to the existing fallback when the row is gone.
- History moves into the menu where there is one. The rule "every entity gets a `<HistoryButton>`" becomes "every entity offers its history, in its menu or as a button".
- An item the user has no permission for is left out. An item the record's state forbids is left out too, as today.

## Create and edit dialogs

- An action that needs input uses one dialog with two steps **(user)**: fill in the form, then review the preview and confirm. Today the form and the preview are two dialogs, one after the other.
- "Back" returns to the form with everything still filled in. A validation error returns to the form by itself and focuses the field.
- The preview protocol does not change: the second step is what `PreviewConfirmDialog` shows today, with the same handling of warnings, rules, and stale or expired previews. Both share that code, so there is still one way to change data.
- An action without input, such as archive, opens at the preview.
- "Add task" stays inline and opens at the preview.
- Closing the dialog discards the form. While an action executes, it cannot be closed, as today.

## Command menu

Dropped on 2026-12-22 **(user)**. Not built, and neither is `?create=1`. If it comes back, it must search records on the server as the user types, because lists are paged.

- `Ctrl/Cmd+K` or the top bar button opens it. It holds actions, pages and projects.
- Pages come from `nav.ts`. A feature registers its actions and its record search in one file, so removing the example removes them. Records load when the menu opens, using the same query as the list page.
- "New project" and "New webhook" open the page with `?create=1`, which opens its create dialog. The parameter is removed at once, so reload and back do not open it again.
- There are no single-letter shortcuts, because they collide with typing and with screen readers. **(my call)**

## Loading, empty and error states

- **`<QueryView>`** wraps a query and chooses between loading, problem, no answer, and content. Pages repeat that choice by hand today. An error during a background refetch still shows above the data, never instead of it.
- Nothing shows for the first 300 ms **(my call)**, then a skeleton. A list's skeleton comes from its columns; a detail page passes its own. Screen readers hear "Loading" once.
- After that, old rows stay visible during a refetch. A button that is working shows a spinner and keeps its width.
- **`<EmptyState>`** has two forms. "No projects yet" offers the create action if the user may use it. "No projects match" offers "Clear filters".
- Not found, no access and no answer from the server use the same layout.

## Tooltips

On icon-only buttons (name, and shortcut if any), on text that is cut off, and on relative times (the exact time). They open on hover and on keyboard focus. An icon button also has an `aria-label`.

## Motion

- 100 to 200 ms, ease-out, only opacity and transform. shadcn's own open and close animations stay.
- Pressing a button moves it slightly. Content fades in after a skeleton, but not when it was cached.
- The sidebar keeps shadcn's 200 ms, also for its shortcut, because changing it would mean editing `components/ui`.
- A row that appears or changes while the page is open is highlighted briefly, so a change by another user or an agent is noticed. The first load, sorting and filtering do not trigger it. **(my call)**
- With `prefers-reduced-motion`, movement is switched off by one rule in `index.css`. The row highlight stays, as a still colour.

## The pages

| Page | Search | Filters | Actions |
|---|---|---|---|
| Projects | name | status | Create in a dialog. Row menu: open, rename, archive, history |
| Project | task title | done | Header menu: rename, archive, history. Tasks: "Complete" visible, history in the menu. "Add task" stays inline, because people add several in a row |
| Rules | id, statement, owner, source | strength, in force | None |
| Webhooks | URL | None | Create in a dialog. Row menu: deliveries, history, delete |
| Users | name | role | One Roles column instead of one column per role. Row menu: grant or revoke each role, history |

A role added to the Api must still fail the type check until it has a name.

## Delivery

Three pull requests, each complete and green:

1. **Shell and theme:** `nav.ts`, sidebar, top bar, user menu, dark mode, tokens, `PageHeader`.
2. **Lists and states:** list state, toolbar, action menu, two-step dialogs, `QueryView`, empty states and skeletons, with all pages moved over.
3. **Motion and focus.** Without the command menu, see above.

Each one updates what it changes in `AGENTS.md` ("Frontend rules"), `skill:frontend-feature`, `skill:remove-example` and `skill:add-access-groups`.

## Testing

- Vitest covers the logic, kept in `src/web/src/lib/` without React: reading and writing list state in the URL, filtering and counts, which links a set of permissions gives, and which rows changed.
- A small set of browser tests, about ten, covers the core flows **(user)**: filters surviving a reload, keyboard use of menus and dialogs, focus after a dialog closes, going back from the preview with the form intact, the phone layout, and an automatic accessibility check of each page in light and dark. They run in the `e2e` stage of `scripts/verify.sh` and in CI. The plan chooses the tool. The setup comes with pull request 1, and each pull request adds the tests for its own part.
- Checked by hand in the running app: the look of each page, reduced motion, a viewer and a user without roles, and a second user changing data.
- `scripts/verify.sh` prints `VERIFY OK` for each pull request.

## Left to the builder

Component file names, exact colour values within the contrast rules, icons, skeleton shapes, how a page passes its breadcrumb to the top bar, and how long the row highlight lasts.
