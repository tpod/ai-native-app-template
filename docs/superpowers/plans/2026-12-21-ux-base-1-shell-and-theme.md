# UX Base, Part 1: Shell and Theme Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every page gets a sidebar, a top bar with breadcrumbs, a user menu, a blue accent and a working dark mode, covered by browser tests.

**Architecture:** One list of pages in `src/web/src/lib/nav.ts` feeds the sidebar and the breadcrumbs, and later the command menu. `App.tsx` becomes the shell, built from shadcn `Sidebar`. Browser tests run the real web app on Vite's dev server and answer every `/api` request from typed mocks, so they need no Api or database.

**Tech Stack:** React 19, react-router 8, Tailwind v4, shadcn/ui (`radix-nova`), next-themes 0.4, Vitest, Playwright, axe.

**Spec:** `docs/superpowers/specs/2026-12-21-shared-ux-base-design.md`, sections "Shell", "Look", "Testing" and "Delivery" item 1.

This is the first of three plans, one per pull request. The plans for "Lists and states" and "Command menu and motion" are written after this one is built, because they use its components.

## Global Constraints

- Run every npm and shadcn command from `src/web`.
- Only shadcn components, added with `npx shadcn@latest add <name>`. Never edit files in `src/web/src/components/ui/`, and never let `add` overwrite one: check `git status` after each `add`.
- Tailwind semantic tokens only. No custom CSS; `index.css` changes only in its tokens.
- A link shows only to a user with its permission.
- `BrowserRouter` keeps `useTransitions={false}`.
- There is exactly one `<main>`, with `id={MAIN_ID}` and `tabIndex={-1}`.
- Text contrast is at least 4.5:1 in both themes. Status is never shown by colour alone.
- Lists use the full width up to `max-w-7xl`.
- No change to the Api or to `openapi.json`.
- Framework browser tests use Rules, Webhooks and Users. Only `projects.spec.ts` uses the Projects example, so `skill:remove-example` can delete it.
- Look up library APIs in Context7 and confirm them in `node_modules` before use.

## Review Focus

1. **Going from a record to another page:** the breadcrumb must not keep the record's name. Test in Task 5.
2. **Opening a record from a pasted link:** there is no list state, so the breadcrumb leads to the plain list. Test in Task 5.
3. **A very long record or user name at 375 px:** it is cut off, and the page does not scroll sideways. Tests in Tasks 4 and 5.
4. **A user without roles:** they see the shell, no links, the "no access" message and a working sign-out. Test in Task 4.
5. **A chosen theme after a reload:** it stays, also when the system prefers the other one. Test in Task 4.

## File Structure

| File | Responsibility |
|---|---|
| `src/web/playwright.config.ts` | Browser test setup |
| `src/web/e2e/fixtures.ts` | The `test` object: typed Api mocks, axe check |
| `src/web/e2e/{shell,theme,accessibility,projects}.spec.ts` | Browser tests |
| `src/web/src/lib/nav.ts` | The list of pages, and functions that read it |
| `src/web/src/lib/sidebar-state.ts` | Reads the sidebar's remembered state |
| `src/web/src/lib/roles.ts` | Display names of roles, moved from the Users page |
| `src/web/src/lib/page-title-context.ts` | Carries a page's title to the top bar |
| `src/web/src/components/app-sidebar.tsx` | Sidebar content |
| `src/web/src/components/user-menu.tsx` | Name, roles, theme, sign out |
| `src/web/src/components/top-bar.tsx` | Sidebar toggle and breadcrumbs |
| `src/web/src/components/page-header.tsx` | Heading, description, actions |
| `src/web/src/components/status-badge.tsx` | A coloured dot and a word |
| `src/web/src/App.tsx` | Puts the shell together |

---

### Task 1: Stages of `scripts/verify.sh`

**Files:**
- Modify: `scripts/verify.sh`, `.github/workflows/ci.yml`, `AGENTS.md`

**Interfaces:**
- Produces the stages `build`, `api` (was `test`), `db` (was `test-postgres`) and `web`. Task 2 adds `e2e`. Without an argument every stage runs.

- [ ] **Step 1: Change the script.** The old names are removed, not kept as aliases.
  - A single stage ends with `STAGE OK: <name>. Not a full verify: run scripts/verify.sh before you finish.`
  - Only a full run without a skip prints `VERIFY OK`.
  - A full run with `VERIFY_POSTGRES=0` ends with `VERIFY INCOMPLETE: POSTGRES TESTS SKIPPED` instead, and exits 0. The `db` stage with that variable prints `POSTGRES TESTS SKIPPED` and no `STAGE OK`.
  - Keep calling the stages plainly, as the comment in the script asks, so that a failure stops the run.

- [ ] **Step 2: Use the new names in `ci.yml`.** One step per stage, as today.

- [ ] **Step 3: Document it in `AGENTS.md`,** under "Commands", and correct every other place that names the old stages or the skip:

| Command | Use it while working on |
|---|---|
| `scripts/verify.sh build` | Any C# change, as a quick check |
| `scripts/verify.sh api` | Actions, domain, auth, live updates on the server, `AGENTS.md`, skills |
| `scripts/verify.sh db` | Migrations, EF mappings, locking, outbox or change feed storage |
| `scripts/verify.sh web` | Anything in `src/web`, including the live-update client in `src/web/src/lib/` |
| `scripts/verify.sh` | Always, as the final check |

  Below the table: "A change to an action's input, output or error codes needs `api` and `web`. Stages are for quick feedback only. After the last change, and before you claim that work is done or open a pull request, `scripts/verify.sh` without arguments must print `VERIFY OK`. A stage, or a run with `VERIFY_POSTGRES=0`, never replaces it."

- [ ] **Step 4: Prove it.**
  - `scripts/verify.sh web` prints the `STAGE OK` line and no `VERIFY OK`.
  - `scripts/verify.sh test; echo $?` prints the usage and 2.
  - With a type error added to `src/web/src/lib/labels.ts`, `scripts/verify.sh web; echo $?` prints a non-zero status and no `STAGE OK`. Restore the file.
  - `VERIFY_POSTGRES=0 scripts/verify.sh` ends with the `VERIFY INCOMPLETE` line.
  - `git grep -n "test-postgres"` finds nothing outside `docs/superpowers/`.

- [ ] **Step 5: Commit** as `build: name the verify stages and require the full run`.

---

### Task 2: Browser test setup

**Files:**
- Create: `src/web/playwright.config.ts`, `src/web/e2e/fixtures.ts`, `src/web/e2e/shell.spec.ts`
- Modify: `src/web/package.json`, `src/web/tsconfig.app.json`, `src/web/tsconfig.node.json`, `src/web/eslint.config.js`, `scripts/verify.sh`, `.github/workflows/ci.yml`, `.gitignore`, `.github/dependabot.yml`, `AGENTS.md`

**Interfaces:**
- Produces, from `e2e/fixtures.ts`:

```ts
export type MockApi = {
  /** Replaces parts of the signed-in user. The default is alice, an admin with every permission the web app asks for. */
  signInAs(user: Partial<SessionUser>): void
  /** The answer to `POST /api/queries/<name>`. */
  onQuery<N extends QueryName>(name: N, result: QueryResult<N>): void
  /** Sends a `changes` event on the open change stream, as when another user or an agent changed something. */
  change(type: string, id: string): Promise<void>
}
export const test: /* Playwright's test, extended with the auto fixture `api: MockApi` */
export { expect }
/** Fails with the list of violations. Checks WCAG 2.0 and 2.1, levels A and AA. */
export function expectAccessible(page: Page): Promise<void>
```

- [ ] **Step 1: Install.** Run `npm install -D @playwright/test @axe-core/playwright`, then `npx playwright install --only-shell chromium`.

- [ ] **Step 2: Write the config.** `testDir: './e2e'`, `baseURL` and `webServer.url` `http://localhost:5199`, `webServer.command` `npm run dev -- --port 5199 --strictPort`, `reuseExistingServer: false`, `fullyParallel: true`, `forbidOnly` in CI, no retries, `trace: 'retain-on-failure'`, one project using the `Desktop Chrome` device.

- [ ] **Step 3: Write the fixtures.** Requirements the mock must meet:
  - Match requests with a function, `(url) => url.pathname.startsWith('/api/')`. A glob such as `**/api/**` also catches Vite's own `/src/api/actions.ts`.
  - `GET /api/auth/session` answers `{ provider: 'dev', user }`.
  - The first `GET /api/changes` answers `text/event-stream` with `retry: 50` and a `hello` event for the signed-in user. The browser then reconnects, and that request stays open until `api.change()` answers it with a `changes` event. So a refetch after `change()` can only come from that event. Open requests are released when the test ends.
  - Any other `/api` request gets status 500, and its method and path fail the test when it ends.
  - An uncaught exception or a `console.error` in the page also fails the test when it ends.
  - The types come from `@/api/session` and `@/api/actions`, so a contract change breaks the type check.

- [ ] **Step 4: Write the first test** in `e2e/shell.spec.ts`:

```ts
test('shows the page for the address', async ({ page, api }) => {
  api.onQuery('list_users', [])
  await page.goto('/admin/users')
  await expect(page.getByRole('heading', { level: 1, name: 'Users' })).toBeVisible()
})

test('shows a change by another user without a reload', async ({ page, api }) => {
  api.onQuery('list_users', [])
  await page.goto('/admin/users')
  await expect(page.getByText('No users yet.')).toBeVisible()

  api.onQuery('list_users', [{ id: bobId, name: 'bob', roles: [] }]) // with every field UserDto has
  await page.waitForTimeout(500)
  await expect(page.getByText('bob')).toBeHidden() // nothing polls

  await api.change('User', bobId)
  await expect(page.getByText('bob')).toBeVisible()
})

test('fails on a request that has no mock', async ({ page }) => {
  test.fail()
  await page.goto('/admin/users')
  await expect(page.getByRole('heading', { level: 1, name: 'Users' })).toBeVisible()
})
```

- [ ] **Step 5: Wire it up.**
  - `package.json`: `"test": "vitest run --dir src"` (Vitest would otherwise run the `.spec.ts` files) and `"test:e2e": "playwright test"`.
  - `tsconfig.app.json`: include `["src", "e2e"]`. `tsconfig.node.json`: include `["vite.config.ts", "playwright.config.ts"]`.
  - `eslint.config.js`: turn `react-hooks/rules-of-hooks` off for `e2e/**`, because Playwright's fixture callback is named `use`.
  - `.gitignore`: `src/web/test-results/` and `src/web/playwright-report/`.
  - `scripts/verify.sh`: a stage `e2e`, last in the full run, that runs `npx playwright install --only-shell chromium` and then `npm run test:e2e`. Share the `npm ci` step with `web`. Both stages change into `src/web`, so make that work in one run. Add a "Browser tests" step to `ci.yml`, with the same condition as "Web checks".
  - `.github/dependabot.yml`: the comment says CI never opens the web app in a browser. Correct it: CI now does, but it does not judge the look, so Tailwind and Vite still wait for a person.
  - `AGENTS.md`: add the row "Web browser tests (Playwright, mocked Api)" with `cd src/web && npm run test:e2e` to "Commands", and to the stage table `scripts/verify.sh e2e`: "Pages, components, navigation, theme, live updates in the browser".

- [ ] **Step 6: Run.** `npm run test:e2e` reports 3 passed. `npm run typecheck && npm run lint && npm run test` exit 0, and Vitest runs the same three files as before.

- [ ] **Step 7: Prove that failure is seen.** Change the expected heading to `Nope`, run `npm run test:e2e; echo $?`, expect a non-zero status, and restore it.

- [ ] **Step 8: Commit** as `test(web): add browser tests with a mocked Api`.

---

### Task 3: Theme and colours

**Files:**
- Create: `src/web/src/components/status-badge.tsx`, `src/web/e2e/theme.spec.ts`
- Modify: `src/web/src/index.css`, `src/web/src/main.tsx`, `src/web/src/pages/projects-page.tsx`, `src/web/src/pages/project-detail-page.tsx`

**Interfaces:**
- Produces: `StatusBadge({ tone, children }: { tone: 'success' | 'warning' | 'neutral'; children: ReactNode })`. The dot is `aria-hidden`.

- [ ] **Step 1: Write the failing tests** in `e2e/theme.spec.ts`:

```ts
for (const scheme of ['light', 'dark'] as const) {
  test(`follows a system that prefers ${scheme}`, async ({ page, api }) => {
    api.onQuery('list_users', [])
    await page.emulateMedia({ colorScheme: scheme })
    await page.goto('/admin/users')
    await expect(page.getByRole('heading', { level: 1 })).toBeVisible()
    await expect(page.locator('html')).toHaveClass(new RegExp(`\\b${scheme}\\b`))
  })
}
```

- [ ] **Step 2: Run** `npm run test:e2e -- theme`. Expected: 2 failed.

- [ ] **Step 3: Add the provider.** In `main.tsx`, put `<ThemeProvider attribute="class" defaultTheme="system" enableSystem disableTransitionOnChange>` from `next-themes` around everything inside `StrictMode`, so that `<Toaster>` gets the theme too. If React logs an error about the script tag the provider renders, fix it with the provider's `scriptProps`; do not silence the check in the fixtures.

- [ ] **Step 4: Set the tokens** in `index.css`, and add `--color-success` and `--color-warning` to `@theme inline`:

| Token | Light | Dark |
|---|---|---|
| `--primary`, `--sidebar-primary` | `oklch(0.488 0.243 264.376)` | `oklch(0.707 0.165 254.624)` |
| `--primary-foreground`, `--sidebar-primary-foreground` | `oklch(0.985 0 0)` | `oklch(0.205 0 0)` |
| `--success` | `oklch(0.527 0.154 150.069)` | `oklch(0.792 0.209 151.711)` |
| `--warning` | `oklch(0.555 0.163 48.998)` | `oklch(0.828 0.189 84.429)` |

  The dark accent is light with dark text, because the light theme's blue is too dark to read on a dark page.

- [ ] **Step 5: Write `StatusBadge`** on shadcn `Badge` with `variant="outline"`. Use it for the project status (active: success, archived: neutral) and a task's state (done: success, open: neutral), with the same words as today.

- [ ] **Step 6: Run** `npm run test:e2e -- theme`. Expected: 2 passed. `npm run typecheck && npm run lint` exit 0.

- [ ] **Step 7: Commit** as `feat(web): follow the system theme and add an accent colour`.

---

### Task 4: Sidebar, top bar and user menu

**Files:**
- Create: `src/web/src/lib/nav.ts`, `src/web/src/lib/nav.test.ts`, `src/web/src/lib/sidebar-state.ts`, `src/web/src/lib/sidebar-state.test.ts`, `src/web/src/lib/roles.ts`, `src/web/src/components/app-sidebar.tsx`, `src/web/src/components/user-menu.tsx`, `src/web/src/components/top-bar.tsx`
- Modify: `src/web/src/App.tsx`, `src/web/src/pages/users-page.tsx`, `src/web/eslint.config.js`, `src/web/e2e/shell.spec.ts`, `src/web/e2e/theme.spec.ts`

**Interfaces:**
- Consumes: `test`, `expect`, `MockApi` (Task 2), `ThemeProvider` (Task 3).
- Produces:

```ts
// lib/nav.ts
export type NavItem = {
  to: string
  label: string
  icon: LucideIcon
  group: 'main' | 'admin'
  permission: string
  /** Path prefix of the record pages below this one, e.g. `/projects/`. */
  section?: string
}
export const navItems: NavItem[]
export type NavGroup = { label?: string; items: NavItem[] }
/** The links this user may follow. A group without links is left out. */
export function visibleNav(can: (permission: string) => boolean): NavGroup[]
/** The page an address belongs to, and whether it is that page itself or a record below it. */
export function currentNav(pathname: string): { item: NavItem; exact: boolean } | undefined

// lib/sidebar-state.ts
/** What shadcn's sidebar last wrote to its `sidebar_state` cookie; open when there is none. */
export function sidebarWasOpen(cookies: string): boolean

// lib/roles.ts
export const roleNames: Record<Role, string>

// components
export function AppSidebar(): JSX.Element
export function UserMenu(): JSX.Element
export function TopBar(): JSX.Element
```

- [ ] **Step 1: Write the failing unit tests.**

```ts
// nav.test.ts
const labels = (...permissions: string[]) =>
  visibleNav((p) => permissions.includes(p)).map((g) => [g.label, g.items.map((i) => i.label)])

test('groups the links', () => {
  expect(labels('rules.read', 'webhooks.read', 'users.read')).toEqual([
    [undefined, ['Rules']],
    ['Administration', ['Webhooks', 'Users']],
  ])
})
test('leaves out what the user may not open, and a group without links', () => {
  expect(labels('rules.read')).toEqual([[undefined, ['Rules']]])
  expect(labels()).toEqual([])
})
test('finds the page of an address', () => {
  expect(currentNav('/admin/users')).toMatchObject({ item: { label: 'Users' }, exact: true })
  expect(currentNav('/nowhere')).toBeUndefined()
})
// Its own test, so that skill:remove-example can delete it.
test('finds the page of a project', () => {
  expect(currentNav('/')).toMatchObject({ item: { label: 'Projects' }, exact: true })
  expect(currentNav('/projects/1')).toMatchObject({ item: { label: 'Projects' }, exact: false })
})

// sidebar-state.test.ts
test.each([
  ['', true],
  ['sidebar_state=true', true],
  ['theme=x; sidebar_state=false', false],
  ['other_sidebar_state=false', true],
])('reads %j as %s', (cookies, open) => expect(sidebarWasOpen(cookies)).toBe(open))
```

- [ ] **Step 2: Run** `npm run test`. Expected: both new files fail, because the modules do not exist.

- [ ] **Step 3: Implement** `nav.ts`, `sidebar-state.ts` and `roles.ts`. `navItems` takes its entries from `links` in `App.tsx`, in the order Projects, Rules, Webhooks, Users. `roleNames` moves out of `users-page.tsx` with its comment. Run `npm run test`; expected: all pass.

- [ ] **Step 4: Add the components.** `npx shadcn@latest add sidebar dropdown-menu avatar breadcrumb`. This also adds `separator`, `skeleton` and `src/hooks/use-mobile.ts`. Answer no to every overwrite. Add `src/hooks/use-mobile.ts` to `ignores` in `eslint.config.js`: it comes from shadcn like `components/ui`. `git status` must show no changed file under `src/components/ui/`, only new ones.

- [ ] **Step 5: Write the failing browser tests** in `e2e/shell.spec.ts`, with `list_users` answering `[]` and starting at `/admin/users`:

| Test | Assertions |
|---|---|
| `lists the pages and marks the current one` | In `navigation` named `Main`: links Rules, Webhooks and Users; Users has `aria-current="page"` |
| `shows a user without roles the shell only` | `api.signInAs({ roles: [], permissions: [] })`: no link in the navigation, the text "You have no access yet. Ask an administrator for a role.", and the user menu has "Sign out" |
| `remembers a collapsed sidebar` | Click "Toggle Sidebar", then reload: `[data-slot="sidebar"]` has `data-state="collapsed"`. Hovering the Users link shows a tooltip "Users" |
| `toggles the sidebar from the keyboard` | `Control+b` changes `data-state` to `collapsed` |
| `skips to the content` | The first `Tab` focuses the link "Skip to content"; `Enter` focuses `main`; the address does not change |
| `moves focus to the content after navigation` | Click Rules (`list_rules` answers `[]`): `main` has focus |
| `opens as a drawer on a phone and closes after navigation` | At 375 × 812: no visible navigation; the toggle opens a dialog with the links; clicking Rules shows its heading and closes the dialog |
| `cuts off a long user name` | Name of 200 characters without spaces, at 375 px and at 1280 px: `document.documentElement.scrollWidth` equals `clientWidth`, also with the drawer open |

  In `e2e/theme.spec.ts`, add `keeps the chosen theme`: with a system that prefers light, choose "Dark" in the user menu, reload, and expect the class `dark`.

- [ ] **Step 6: Run** `npm run test:e2e`. Expected: the new tests fail.

- [ ] **Step 7: Build the shell.**
  - `App.tsx`: `SidebarProvider` with `defaultOpen={sidebarWasOpen(document.cookie)}`, the skip link, `AppSidebar`, then a `div` (`flex min-w-0 flex-1 flex-col`) with `TopBar` and `<main>`. Do not use `SidebarInset`: it renders a second `<main>`. Inside `<main>`, a wrapper with `mx-auto w-full max-w-7xl p-4 md:p-6` holds the outlet or the no-roles message. `useFocusOnNavigation` stays as it is.
  - The skip link is hidden until focused. It calls `focusMain()` and prevents the default, so the address keeps its query.
  - `AppSidebar`: `collapsible="icon"`. The header links to `/` with the app name. The content is `<nav aria-label="Main">` with one `SidebarGroup` per group and `SidebarMenuButton asChild tooltip={label} isActive` per link. `aria-current` is `page` for the page itself and `true` for a record below it. Clicking a link calls `setOpenMobile(false)`. The footer holds `UserMenu`.
  - `UserMenu`: the trigger shows the avatar with the first letter, the name cut off with a `title`, and the role names, or "No role". Its accessible name is `Account: <name>`. The menu holds the badge "Dev sign-in" when `provider === 'dev'`, a radio group "Theme" with System, Light and Dark, and "Sign out", which keeps today's mutation, pending state and error toast.
  - `TopBar`: `SidebarTrigger` and a `Breadcrumb` with the label of `currentNav(pathname)`. Task 5 adds records.

- [ ] **Step 8: Run** `npm run test:e2e && npm run test && npm run typecheck && npm run lint`. Expected: all pass.

- [ ] **Step 9: Commit** as `feat(web): add a sidebar, a top bar and a user menu`.

---

### Task 5: Page headers and breadcrumbs

**Files:**
- Create: `src/web/src/lib/page-title-context.ts`, `src/web/src/components/page-header.tsx`, `src/web/e2e/projects.spec.ts`
- Modify: `src/web/src/hooks/use-page-title.ts`, `src/web/src/App.tsx`, `src/web/src/components/top-bar.tsx`, `src/web/src/components/require-permission.tsx`, all six files in `src/web/src/pages/`

**Interfaces:**
- Consumes: `currentNav`, `TopBar` (Task 4), `StatusBadge` (Task 3).
- Produces:

```ts
// lib/page-title-context.ts: the shown title and its setter, provided by App
export type PageTitle = { title?: string; setTitle: (title?: string) => void }
export const PageTitleContext: Context<PageTitle>

// hooks/use-page-title.ts: same signature as today. It now also sets the context, and clears it on unmount.
export function usePageTitle(title?: string): void

// components/page-header.tsx
export function PageHeader(props: {
  title: string
  description?: string
  /** Beside the title, such as a status. */
  children?: ReactNode
  actions?: ReactNode
}): JSX.Element
```

The spec lets `PageHeader` set the document title. `usePageTitle` keeps that job instead, because a page needs its title while it loads and when it fails, when there is no header yet.

- [ ] **Step 1: Write the failing tests** in `e2e/projects.spec.ts`. The breadcrumb is the `navigation` named `breadcrumb`. One more test checks that the sidebar's Projects link has `aria-current="page"` on the list and `"true"` on a project.

| Test | Assertions |
|---|---|
| `leads back to the filtered list` | From `/?status=active`, open "Alpha": the breadcrumb shows Projects and Alpha, and Alpha has `aria-current="page"`. Clicking Projects leads to `/?status=active` |
| `leads to the plain list from a pasted link` | Open `/projects/<id>` directly: the Projects crumb has `href="/"` |
| `drops the record from the breadcrumb on another page` | From the project, click Rules in the sidebar: the breadcrumb is only "Rules" |
| `cuts off a long name on a phone` | Name of 200 characters without spaces, at 375 px: `scrollWidth` equals `clientWidth`, and the heading shows the whole name |
| `names the tab after the project` | The title is `Alpha · AppTemplate` |

- [ ] **Step 2: Run** `npm run test:e2e -- projects`. Expected: the breadcrumb tests fail.

- [ ] **Step 3: Implement.** `TopBar` shows one crumb on a page. On a record it links to `item.to + listSearch`, followed by the title from the context. It reads `listSearch` from `location.state`, which the list already sets. While the title is unknown it shows only the link. On an address without a page it shows the title.

- [ ] **Step 4: Move the pages over.** Each page, `NotFoundPage` and `NoAccess` use `PageHeader` with today's texts and controls. The project page loses its "← Projects" link, also in its error state, because the breadcrumb does that now. Its status and history button go in `children`, and Archive in `actions`. The heading stays the only `<h1>`.

- [ ] **Step 5: Run** `npm run test:e2e && npm run test && npm run typecheck && npm run lint`. Expected: all pass.

- [ ] **Step 6: Commit** as `feat(web): add page headers and breadcrumbs`.

---

### Task 6: Accessibility check, docs and final verification

**Files:**
- Create: `src/web/e2e/accessibility.spec.ts`
- Modify: `AGENTS.md`, `.claude/skills/frontend-feature/SKILL.md`, `.claude/skills/remove-example/SKILL.md`, `.claude/skills/add-access-groups/SKILL.md` (only if it names the header or `links`), the spec's status line

**Interfaces:**
- Consumes: everything above.

- [ ] **Step 1: Write the test.** For `light` and `dark`, open Rules, Webhooks and Users, each with one realistic row, wait for the row, and call `expectAccessible(page)`. Once per theme, also check the page with the user menu open. `projects.spec.ts` does the same for the list and the project page.

- [ ] **Step 2: Run** `npm run test:e2e`. Fix each violation in the app or in the tokens. Do not exclude elements or turn rules off. If one comes from `components/ui`, fix it with a prop or a class on our side, and stop and report if that is impossible.

- [ ] **Step 3: Update the docs.**
  - `AGENTS.md`, "Frontend rules": a page adds one entry to `navItems` in `src/web/src/lib/nav.ts`, with the same permission as its route. Pages use `<PageHeader>`, and `<StatusBadge>` for states. Browser tests live in `src/web/e2e/` and mock the Api with `api.onQuery`.
  - `skill:frontend-feature`, section 6: replace the `links` step with `navItems` and its fields; show `PageHeader`; add a step for a browser test of a new page, including `expectAccessible`. Section 8 lists `npm run test:e2e`.
  - `skill:remove-example`: step 8c deletes the Projects entry of `navItems` in `nav.ts`, and the test "finds the page of a project" in `nav.test.ts`. The home page needs no entry, because the app name links to it and the top bar shows its title. Add `src/web/e2e/projects.spec.ts` to the files to delete, and change the "header's Projects link" row of its table. Use `PageHeader` in the sample `home-page.tsx`.
  - Spec status: `approved. Part 1 is implemented; parts 2 and 3 are not.`

- [ ] **Step 4: Check `skill:remove-example`** in a temporary worktree: follow step 8 only, then run `npm run typecheck && npm run lint && npm run test && npm run test:e2e`. Expected: all pass, because the client types may still name Projects. Remove the worktree afterwards.

- [ ] **Step 5: Look at it.** Run the app with `dotnet run --project src/AppTemplate.AppHost`. Check each page in light and dark, at 375 px and desktop width, as administrator, as viewer (`X-Dev-Roles` or the sign-in form) and without roles. Save screenshots for the pull request.

- [ ] **Step 6: Run** `scripts/verify.sh`. Expected: it ends with `VERIFY OK`.

- [ ] **Step 7: Commit** as `docs: describe the app shell and the browser tests`.
