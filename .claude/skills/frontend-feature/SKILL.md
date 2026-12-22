---
name: frontend-feature
description: Use when adding or changing a page in src/web for an action or query, using the generated client, TanStack Query, DataTable, PreviewConfirmDialog and shadcn components.
---

# Frontend feature

The web app is React + Vite + TypeScript with Tailwind v4, shadcn/ui (radix base, lucide icons), TanStack Query, TanStack Table v9 and react-router. It talks to the Api only through the client generated from `src/web/openapi.json`. Run every npm and shadcn command from `src/web`.

Worked examples: `src/web/src/pages/projects-page.tsx` (list, filter, create) and `src/web/src/pages/project-detail-page.tsx` (detail, child table, row actions, destructive action).

## 1. Make sure the client knows the action

The action must already exist (`skill:add-action`). Regenerate after any Api contract change:

```bash
scripts/update-openapi.sh
cd src/web && npm run gen:api
```

Never edit `src/web/src/api/schema.d.ts` by hand. `scripts/verify.sh` fails when it drifts from `src/web/openapi.json`.

## 2. Typed calls

`src/web/src/api/actions.ts` derives names and types from the schema:

| Need | Use |
|---|---|
| Run a query | `runQuery('list_projects', { status: ['active'] })` |
| Row or result type | `QueryResult<'list_projects'>['items'][number]` for a paged list, `QueryResult<'list_rules'>[number]` for one that loads in full, `QueryResult<'get_project'>['tasks'][number]` |
| Input type of an action | `ActionInput<'rename_project'>` |
| Preview / execute by hand | `previewAction(name, input)`, `executeAction(name, input, previewToken)`; prefer the dialog below |

Every call returns `{ data } | { problem }`, where `problem` is the ProblemDetails body (`code`, `suggestion`, `traceId`, …). It never throws for an error response. Check `'problem' in result` and render `<ProblemAlert problem={result.problem} />` (`src/web/src/components/problem-alert.tsx`).

## 3. Reads with TanStack Query

```tsx
const { data, error, refetch, isPlaceholderData } = useQuery({
  queryKey: ['projects', status],
  queryFn: () => runQuery('list_projects', { status: status ? [status] : null }),
  placeholderData: keepPreviousData, // only for a list with a filter or search
})

{error && <LoadError error={error} onRetry={refetch} />}
{!data ? (
  !error && <Loading />
) : 'problem' in data ? (
  <ProblemAlert problem={data.problem} />
) : (
  <DataTable columns={columns} data={data.data.items} emptyText="No projects yet." stale={isPlaceholderData} />
)}
```

Key queries by aggregate: `['<aggregates>', filters]` for lists and `['<aggregate>', id]` for detail. After a successful execute, `PreviewConfirmDialog` (`src/web/src/components/preview-confirm-dialog.tsx`) invalidates every query except previews, so your page refetches without any change to the dialog.

`<LoadError>` and `<Loading>` are in `src/web/src/components/load-state.tsx`. Show the error above data you already have, never instead of it: a failed background refetch must not unmount a form someone is typing in.

Pages update by themselves: `<LiveUpdates>` (`src/web/src/components/live-updates.tsx`) refetches every active query, except previews, when anything the user may see changes. So do not add a `refetchInterval`, except for data that changes without a domain event, such as outbox deliveries. Refetches do not keep an idle session alive: `isBackground` (`src/web/src/lib/background.ts`) marks queries, actions and session reads as background once nobody has touched the page for a minute. The change stream cannot send the header; the Api knows it by its path.

Keep a list's filter or search in the URL with `useSearchParams` and `{ replace: true }`, so back, reload and sharing keep it. Pass typed text through `useDebouncedValue` (`src/web/src/hooks/use-debounced-value.ts`) before it goes into a query key.

## 4. Lists use `<DataTable>`

`src/web/src/components/data-table.tsx`, with click-to-sort headers.

**Paged lists are not finished in the web app.** `<DataTable>` sorts only the rows it is given and has no page controls, so for a paged query (`list_projects`, `list_users`) these examples show the first 25 rows and sort only those. Paging and sorting on the server come with `<DataTable>`'s server mode (`docs/superpowers/specs/2026-12-21-server-side-lists-design.md`). Do not build page controls for one page.

```tsx
type Summary = QueryResult<'list_projects'>['items'][number]

const columns: DataTableColumn<Summary>[] = [
  { accessorKey: 'name', header: 'Name' },
  {
    accessorKey: 'status',
    header: 'Status',
    cell: ({ row: { original: { status } } }) => (
      <StatusBadge tone={status === 'active' ? 'success' : 'neutral'}>{status}</StatusBadge>
    ),
  },
]

<DataTable columns={columns} data={data.data.items} emptyText="No projects yet." />
```

Every row needs a string `id`: rows are keyed by it, so a dialog opened from one row stays with that entity when the list changes. Keep `columns` stable: define it at module scope, or in `useMemo` when it needs props (row action buttons). A new array on every render rebuilds the table. Set `enableSorting: false` on action columns.

Below the `md` breakpoint each row becomes a card: the first column is its title, the others get their header as a label. So put the name first, and check a new list at 375 px. A button that repeats per row needs an `aria-label` that starts with its visible text and names the row, e.g. `Complete ${task.title}`.

### Every entity gets a history button

Every page that shows an aggregate or a child entity puts a `<HistoryButton>` (`src/web/src/components/history-button.tsx`) on it: beside a detail page's title, and in a column of each list row. It opens the entity's business history from `get_history` in a side panel.

```tsx
<HistoryButton aggregateType="Project" aggregateId={project.id} label={project.name} />
{/* A child entity has no history of its own: pass its root, plus a filter on its id key in the event payloads. */}
<HistoryButton aggregateType="Project" aggregateId={projectId} filter={{ key: 'taskId', value: task.id }} label={task.title} />
```

The panel's query key is `['history', aggregateType, aggregateId]` and it fetches only while open, so the invalidate-after-execute rule keeps it fresh.

### Business rules stay out of the way

Don't list rules on a detail page. `<PreviewConfirmDialog>` shows a rule and its source when the user tries an action that breaks it, the history panel shows overridden rules, and `/rules` is the catalogue.

## 5. Every mutation goes through `<PreviewConfirmDialog>`

```tsx
<PreviewConfirmDialog
  action="archive_project"
  input={{ projectId: id }}
  title="Archive project"
  done="Project archived"
  destructive
  trigger={<Button variant="destructive">Archive</Button>}
/>
```

It previews when it opens, shows `summary`, `changes`, `sideEffects` and `warnings`, executes with the preview token on confirm, and shows a Re-preview button on `preview.stale` or `preview.expired`. `title` is a command, because it also labels the confirm button; `done` is the success toast. A preview without changes has no confirm button. Pass `destructive` for actions with `Destructive = true`. Never call `executeAction` without a preview in the UI. Don't offer an action the domain refuses in the entity's current state, such as renaming an archived project.

For an action whose input is one text value, use `<InputActionForm>` (`src/web/src/components/input-action-form.tsx`). It wraps the dialog and shows a validation error of `field` under the input:

```tsx
<InputActionForm
  action="rename_project"
  label="Name"
  initialValue={project.name}
  submitLabel="Rename"
  title="Rename project"
  done="Project renamed"
  field="name"
  toInput={(name) => ({ projectId: id, name })}
/>
```

In a larger form, pass `onRefused` to the dialog and read the message with `fieldError` (`src/web/src/lib/problem.ts`), as `src/web/src/components/webhook-create-dialog.tsx` does.

## 6. Page and route

1. Create `src/web/src/pages/<aggregate>-page.tsx` (kebab-case) with a default export that calls `usePageTitle` (`src/web/src/hooks/use-page-title.ts`).
2. Add the route in `src/web/src/main.tsx`, inside the `<Route element={<App />}>` layout route, with the permission of the query the page runs:

   ```tsx
   <Route
     path="invoices/:id"
     element={
       <RequirePermission permission="invoices.read">
         <InvoiceDetailPage />
       </RequirePermission>
     }
   />
   ```

3. If the page is top-level, add a line to `navItems` in `src/web/src/lib/nav.ts`, with the same permission, a lucide icon and a group. The sidebar and the breadcrumbs read it. A page with record pages below it also sets `section`, such as `/invoices/`: the link then stays marked on those pages, and they get a breadcrumb back to it.
4. Start the page with `<PageHeader>` (`src/web/src/components/page-header.tsx`). It holds the only `<h1>`; children go beside the title, `actions` at the other end of the row. Show a status with `<StatusBadge>` (`src/web/src/components/status-badge.tsx`). A record page needs no back link.

   ```tsx
   usePageTitle(invoice?.number ?? 'Invoice') // names the tab and the last breadcrumb

   <PageHeader title={invoice.number} actions={canWrite && <VoidInvoice id={invoice.id} />}>
     <StatusBadge tone="success">paid</StatusBadge>
   </PageHeader>
   ```

5. In a list that filters through the URL, pass the search along on links to a record, as `projects-page.tsx` does with `state={{ listSearch: … }}`. The breadcrumb then leads back to the filtered list.

### Hide what the user may not do

`useCan()` (`src/web/src/lib/session-context.ts`) says whether the signed-in user has a permission. Put every button and form that starts an action behind its action's permission:

```tsx
const canWrite = useCan()('projects.write')

{canWrite && <PreviewConfirmDialog action="archive_project" … />}
```

In a table cell, call it in a small component rendered by the cell, so `columns` can stay at module scope (`RowActions` in `src/web/src/pages/webhooks-page.tsx`). This is for convenience only: the Api checks every call, and a missed button ends in `auth.forbidden`. `<HistoryButton>` hides itself. `<SessionGate>` renders the app only for a signed-in user, and a session that ends leads back to the sign-in page, so a page handles neither.

When the records of a type belong to access groups, the page also needs a group picker, a filter and an empty state: see the web app step of `skill:add-access-groups`.

## 7. Components and styling

- Check what is installed in `src/web/src/components/ui/` first. Add a missing component with `npx shadcn@latest add <component>`, run from `src/web`. Never edit files in `src/web/src/components/ui/`; compose on top in `src/web/src/components/`.
- Follow `skill:shadcn` for component choice and composition (Field/FieldGroup for forms, `Empty`, `Alert`, `Badge`, `size-*`, `data-icon` on icons in buttons, `gap-*` rather than `space-y-*` in new markup). Its context command `npx shadcn@latest info --json` only works from `src/web`, where `components.json` is.
- The `shadcn` MCP server starts at the repo root, where there is no `components.json`. Pass `registries: ["@shadcn"]` to its search and list tools.
- Tailwind semantic tokens only (`bg-background`, `text-muted-foreground`, `text-destructive`). No custom CSS and no raw colors.
- Use `toast` from `sonner` for success messages; `PreviewConfirmDialog` already toasts on execute.

## 8. Verify

Write a browser test for the page in `src/web/e2e/<aggregate>.spec.ts`; `src/web/e2e/projects.spec.ts` is the worked example. Import `test` and `expect` from `src/web/e2e/fixtures.ts`, not from Playwright: that `test` mocks the Api, signs in `alice` as an administrator, and fails on a request without a mock or an error in the console.

```ts
test('the list is accessible', async ({ page, api }) => {
  api.onQuery('list_invoices', [{ id, number: 'INV-1', status: 'paid' }])

  await page.goto('/invoices')

  await expect(page.getByRole('link', { name: 'INV-1' })).toBeVisible()
  await expectAccessible(page)
})
```

Run the check in both themes with `test.use({ colorScheme })`. Use `api.signInAs({ … })` to be a user with fewer permissions, `await api.connected()`, a wait until `api.queried(name)` counts the refetch that connecting starts, and then `api.change(type, id)` to send a live update, and `phone` with `expectNoSidewaysScroll` for the small screen. A violation is a fault in the page: fix it there, and never exclude it from the check.

While you work, from the repository root (the commands above run in `src/web`):

```bash
scripts/verify.sh web       # types, lint, unit tests, build
scripts/verify.sh e2e       # browser tests
```

Then `scripts/verify.sh` must print `VERIFY OK`. To click through, run `dotnet run --project src/AppTemplate.AppHost` and open the `web` resource's URL from the Aspire dashboard (`http://localhost:15165`). Sign in with any name; sign in again as a viewer, and with no roles, to see the page as those users do. Vite proxies `/api` and `/mcp` to the Api.
