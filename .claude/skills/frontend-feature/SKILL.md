---
name: frontend-feature
description: Use when adding or changing a page in src/web for an action or query, using the generated client, TanStack Query, QueryView, PagedListView, ListView, ActionMenu, PreviewConfirmDialog, FormDialog and shadcn components.
---

# Frontend feature

The web app is React + Vite + TypeScript with Tailwind v4, shadcn/ui (radix base, lucide icons), TanStack Query, TanStack Table v9 and react-router. It talks to the Api only through the client generated from `src/web/openapi.json`. Run every npm and shadcn command from `src/web`.

Worked examples: `src/web/src/pages/buildings-page.tsx` (list, filter, create, row menu) and `src/web/src/pages/building-detail-page.tsx` (detail, a list of its homes, page menu, its own settings).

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
| Run a query | `runQuery('list_buildings', { status: ['active'] })` |
| Row or result type | `QueryResult<'list_buildings'>['items'][number]` for a paged list, `QueryResult<'list_rules'>[number]` for one that loads in full, `QueryResult<'get_contractor'>['certificates'][number]` |
| Input type of an action | `ActionInput<'rename_building'>` |
| Preview / execute by hand | `previewAction(name, input)`, `executeAction(name, input, previewToken)`; prefer the dialogs below |

Every call returns `{ data } | { problem }`, where `problem` is the ProblemDetails body (`code`, `suggestion`, `traceId`, …). It never throws for an error response.

## 3. Reads go through `<QueryView>`

`<QueryView>` (`src/web/src/components/query-view.tsx`) shows every state of a query the same way: a skeleton when loading takes longer than 300 ms, "Not found" and "No access" for a 404 or 403, `<ProblemAlert>` for any other problem, and "Could not reach the server" with "Try again" when no answer came. When a refetch fails it keeps the data and shows `<LoadError>` above it, so a form someone is typing in stays. Content fades in after a skeleton, and only then.

Define the query first, in a file for your aggregate such as `src/web/src/api/housing-queries.ts`. Everything that is cached, refetched or loaded ahead uses the definition, so a page never writes a `queryKey` itself:

```ts
// The first argument is the aggregate type as its history names it, such as 'Building'.
export const invoiceList = definePagedList('Invoice', 'list_invoices', { alsoShows: ['Customer'] })
export const invoiceDetail = defineRecord('Invoice', 'get_invoice', (id) => readQuery('get_invoice', { invoiceId: id }), {
  alsoShows: ['Customer'],
})
```

| The query answers with | Define it with |
|---|---|
| One page: `{ items, total, counts }` | `definePagedList` |
| A plain list | `defineList` |
| One record, by id | `defineRecord` |
| Data of no aggregate, such as `list_rules` | `queryOptions` with `keys.app(name)`, as `ruleList` in `src/web/src/api/queries.ts` |

A query over records of every type sets `showsAll` in its `meta`, as `activityList` does.

**Define a query at module level, and shape its answer in `src/web/src/api/`.** What a user opened is stored in the browser, encrypted, for a week, and shows on the next visit while the server answers. The store finds a query again by its definition, and a build with other code in that folder does not read what an older one stored. This needs no code in the page. Pass `{ stored: false }` for data that must not be kept on a computer at all. Data with `queryOptions` of its own is stored only with `meta: { stored: true }`.

**Ask for every query: does it show data of another aggregate, such as a customer's name on an invoice?** Then name that type in `alsoShows`. Without it the page shows the old name after the customer is renamed, and no test or type check tells you.

```tsx
const rules = useQuery(ruleList)

<QueryView query={rules} skeleton={<ListSkeleton columns={columns} />}>
  {(rows) => <ListView … rows={rows} />}
</QueryView>
```

A paged list needs neither `useQuery` nor `<QueryView>` in the page: `<PagedListView>` (section 4) has both.

A record page passes `level={1}` and `<DetailSkeleton />`: nothing above it names the page while it loads. Skeletons are in `src/web/src/components/skeletons.tsx`; `<EmptyState>` (`src/web/src/components/empty-state.tsx`) is the one layout for an empty list, nothing matching, not found and no access.

Pages update by themselves. After a successful execute the dialogs refetch what the action changed, and `<LiveUpdates>` (`src/web/src/components/live-updates.tsx`) refetches what a change by someone else affects: the lists of the changed type, the record itself, and the queries that name the type in `alsoShows`. So do not add a `refetchInterval`, except for data that changes without a domain event, such as outbox deliveries. Refetches do not keep an idle session alive: `isBackground` (`src/web/src/lib/background.ts`) marks queries, actions and session reads as background once nobody has touched the page for a minute. The change stream cannot send the header; the Api knows it by its path.

## 4. Lists use `<PagedListView>` or `<ListView>`

The query decides:

| The query answers with | Use | Searches, filters, sorts and counts |
|---|---|---|
| One page: `{ items, total, counts }`, such as `list_buildings` | `<PagedListView>` (`src/web/src/components/paged-list-view.tsx`) | the server, over every row |
| A plain list, such as `list_rules` | `<ListView>` (`src/web/src/components/list-view.tsx`) | the browser, over the rows it has |

Never give one page of rows to `<ListView>`: it would search that page only.

Both look the same: a search, filters with counts, sortable headers, a column menu and which rows are shown. The search, filters, sort and page live in the address, so back, reload and a shared link keep them; hidden columns are kept in the browser under the list's `id`. They show `empty` when there are no rows at all, and "No buildings match" with "Clear filters" when the filters leave none.

A list of at most 10 rows (`SMALL_LIST` in `src/web/src/lib/list-state.ts`) has no search, filters or column menu until one of them is in use, such as from a link. Once there, they stay while the page is open. A browser test that uses them needs more rows, a larger `total`, or a search in the address.

Give `empty` the button that creates the first record, the same `<DialogButton>` as in the page header (`newBuilding` in `src/web/src/pages/buildings-page.tsx`). Not a `<FormDialog>` with a `trigger`: that one goes away, with what the user typed, when someone else creates a record meanwhile.

### A paged list

It runs the query itself, because what the query asks for is what the list shows. So the page has no `useQuery`.

```tsx
type Summary = QueryResult<'list_buildings'>['items'][number]

// At module scope: they are the list's settings, and a new array each render rebuilds the table.
const columns: DataTableColumn<Summary>[] = [
  { accessorKey: 'name', header: 'Name' },
  {
    accessorKey: 'status',
    header: 'Status',
    cell: ({ row: { original: { status } } }) => (
      <StatusBadge tone={status === 'active' ? 'success' : 'neutral'}>{status}</StatusBadge>
    ),
  },
  { accessorKey: 'homeCount', header: 'Homes', numeric: true },
  { id: 'actions', header: '', enableSorting: false, cell: ({ row }) => <BuildingActions building={row.original} /> },
]
const filters: PagedFilter<'list_buildings'>[] = [
  {
    id: 'status', // the field of the query's input, and its name in the address: ?status=active
    label: 'Status',
    options: [
      { value: 'active', label: 'Active' },
      { value: 'archived', label: 'Archived' },
    ],
  },
]
// For each column that can be sorted, the query's name for that sort. No other column gets a sort header.
const sorts: PagedSorts<'list_buildings'> = { name: 'name', status: 'status' }

<PagedListView
  id="buildings"
  noun="buildings"
  searchLabel="Search buildings"
  list={buildingList}
  prefetch={prefetch}
  columns={columns}
  filters={filters}
  sorts={sorts}
  empty={<EmptyState icon={Building2Icon} title="No buildings yet" action={canManage && newBuilding} />}
/>
```

`prefetch` names the record that a row opens, so that it is there before the user opens it:

```tsx
// At module scope as well.
const prefetch: ListPrefetch = { detail: buildingDetail, rows: 'filtered' }
```

With `detail` alone, a record loads when the mouse rests on its row or the row gets focus, and a list with at most 5 rows loads all of its records. The next page always loads ahead, also without `prefetch`. `rows` adds more:

| `rows` | Loads | Choose it when |
|---|---|---|
| `'none'` (default) | nothing more | records are large or rarely opened, or there is no batch query |
| `'filtered'` | every row on the page, once a search or a filter is set | people filter to find one record and open it |
| `'page'` | every row on the page | people go through the list one record after another |
| a number | the first so many rows; only in `<PagedListView>` | the first few are the ones people open, such as the newest |

Every value but `'none'` needs a record that can be read together with others: add `readMany` to its definition, as `buildingDetail` has, on top of a batch query (`skill:add-action`). The type check refuses it otherwise.

The type check refuses a filter, an option or a sort that the query does not know. The search always goes into the address, so the query must not search a text that may hold a secret.

**A list inside a record's page**, such as the homes of one building, passes `only={{ buildingId: building.id }}`. The user sees no filter for it and cannot clear it. Name the field in the list's definition, `within: ['buildingId']`, so that an empty list says "No homes yet" and not "No homes match". The second list of a page also gets a `prefix`, such as `prefix="jobs."`, which goes before its parameters in the address: otherwise both lists read the same search.

### A list that loads in full

`src/web/src/pages/rules-page.tsx` is the worked example. The page runs the query (section 3), and says what the search looks in and which options a row belongs to:

```tsx
const searchIn = (rule: Rule) => [rule.id, rule.statement, rule.owner]
const filters: ListFilter<Rule>[] = [
  {
    id: 'strength',
    label: 'If broken',
    options: [
      { value: 'hard', label: 'Blocked' },
      { value: 'soft', label: 'Needs a reason' },
    ],
    valuesOf: (rule) => [rule.strength],
  },
]

<ListView
  id="rules"
  noun="rules"
  searchLabel="Search rules"
  columns={columns}
  rows={rows}
  searchIn={searchIn}
  filters={filters}
  empty={<EmptyState icon={ScaleIcon} title="No business rules yet" />}
/>
```

A row with several values matches each of them; give rows without any value an option of their own. Every column has a sort header unless it says `enableSorting: false`. Pass `privateSearch` when `searchIn` holds texts that may contain a secret, such as a webhook's URL: the search then stays out of the address.

### Both

Every row needs a string `id`. The first column names the row and cannot be hidden, nor can a column without a header text. `numeric` aligns a column to the right. The list functions are in `src/web/src/lib/list-state.ts` and `src/web/src/lib/paged-list.ts`.

Below the `md` breakpoint each row becomes a card: the first column is its title, the others get their header as a label. So put the name first, and check a new list at 375 px.

A text that may be long goes in `<TruncatedText>`, and a time in `<RelativeTime>` (`src/web/src/components/truncated-text.tsx`, `relative-time.tsx`): both take focus and show the whole value in a tooltip.

A row that changes or appears while the page is open is highlighted for four seconds, so a change by someone else is noticed. The lists do this themselves (`src/web/src/hooks/use-row-marks.ts`), and say who made the change to a user who may read history. A `<ListView>` needs `changesOf` for the name: `{ type: 'WebhookSubscription' }`, or `{ type: 'Contractor', idKey: 'certificateId' }` for the children of a record. Keep it at module scope. They compare a row's content between two answers, so a row must not hold a value that differs on every request, such as "seconds ago". A `<ListView>` of a record's children gets `key={id}` of the record: the children of another record are another list, not changes.

## 5. Actions go in an `<ActionMenu>`

Each record gets one menu, "Actions for <name>", in the last column of a list and in the `actions` of a record page's `<PageHeader>`. It renders nothing when the user may do none of its items, and puts destructive items last, after a line.

```tsx
function BuildingActions({ building }: { building: Summary }) {
  const can = useCan()
  const { search } = useLocation()
  return (
    <ActionMenu
      label={`Actions for ${building.name}`}
      subject={{ type: 'Building', id: building.id }}
      items={[
        // With the list's search, so the breadcrumb on the record leads back to the same list.
        { label: 'Open', icon: ArrowRightIcon, to: `/buildings/${building.id}`, state: { listSearch: search } },
        historyItem({ aggregateType: 'Building', aggregateId: building.id, label: building.name }, can),
        can('buildings.manage') && {
          label: 'Archive',
          icon: ArchiveIcon,
          destructive: true,
          action: 'archive_building',
          blocked: building.status === 'archived' && 'This building is archived.',
          dialog: (control) => (
            <PreviewConfirmDialog
              control={control}
              action="archive_building"
              input={{ buildingId: building.id }}
              title={`Archive ${building.name}`}
              done="Building archived"
              destructive
            />
          ),
        },
      ]}
    />
  )
}
```

Leave an item out when the user has no permission for it. When the record does not allow it now, keep it and say why, so nobody has to look for it:

- `blocked` is the reason in the record's own state, or `false`. The item is grey, shows the reason under its label, can be reached with the keyboard and does nothing.
- `action` names the action the item runs. With `subject` on the menu, `check_rules` is read when the menu opens, and an item whose action a hard business rule blocks now shows that rule. A soft rule does not block: the dialog asks for a reason. The rules cover business rules only, so an item that looks possible can still be refused by the preview.

The menu opens the dialog above the page (`<DialogHost>` in `src/web/src/App.tsx`), so the dialog stays on its record when a refetch removes the row, and focus returns to the menu button, or to the list when the button is gone. Going to another page closes it. The one action a user repeats down a list, such as "Complete", may stay a button beside the menu: a `<DialogButton>` (`src/web/src/components/dialog-button.tsx`), whose `dialog` works as in a menu item; its `aria-label` names the row: `Complete ${task.title}`.

### Every entity offers its history

Every aggregate and child entity a page shows offers its business history. A record's own page has `<RecentChanges>` (`src/web/src/components/recent-changes.tsx`) beside its content: the five newest changes and "Show all", behind `can('history.read')`. A row in a list has `historyItem` (`src/web/src/lib/history-item.tsx`) in its menu, or a `<HistoryButton>` (`src/web/src/components/history-button.tsx`) where it has no menu. Both open `get_history` in a side panel and leave themselves out for users without `history.read`.

```tsx
historyItem({ aggregateType: 'Building', aggregateId: building.id, label: building.name }, can)
// A child entity has no history of its own: pass its root, plus a filter on its id key in the event payloads.
historyItem({ aggregateType: 'Contractor', aggregateId: contractorId, filter: { key: 'certificateId', value: certificate.id }, label: certificate.reference }, can)
```

### What happens by itself later

When an action plans runs about a record (`ctx.Schedule`), the record's own page shows them with `<PlannedRuns subjectType="Repair" subjectId={id} name={…} />` (`src/web/src/components/planned-runs.tsx`), beside the content and above `<RecentChanges>`. It has the menu per run and Pause or Resume, and leaves itself out for users without `schedule.read`. Leave it off a record that is over, where nothing more can happen. `src/web/src/pages/repair-detail-page.tsx` is the example.

### Business rules stay out of the way

Don't list rules on a detail page. The dialogs show a rule and its source when the user tries an action that breaks it, the history panel shows overridden rules, and `/rules` is the catalogue.

## 6. Every mutation is previewed

### With or without the dialog

`<PreviewConfirmDialog>`, `<FormDialog>` and `<InputActionForm>` take `confirm`:

| `confirm` | What a press does |
|---|---|
| `"always"` (default) | Shows the review, and executes on confirm. Every example in the template uses it |
| `"when-needed"` | Previews and executes at once, with a spinner on the button. The review opens only when a business rule is broken, the preview has another warning, nothing would change, or the server refuses |

A `destructive` action always asks. `when-needed` suits a frequent, harmless action that is easy to correct, such as completing a task. Keep `"always"` when the review tells the user something they need before they decide, or when the action reaches people outside the app. Ask the user which buttons should skip it; do not decide that alone. Several can run at once, and going to another page does not stop one. In a `<FormDialog>` it takes one step instead of two, and the dialog stays on screen while it runs; going to another page then closes it, as it closes any form, also when the server still had something to ask. A new button that uses it gets a browser test of its own; the shared behaviour is tested in `src/web/e2e/confirm.spec.ts`.

### What the review says

Each change is one line with the field's name and its values in words: `dueDate` reads "Due date", `true` reads "Yes". Ids, event names and payloads are under "Technical details", and webhooks are named by host. When a name or a value does not say enough, add words for it to `src/web/src/lib/change-labels.ts`, by entity class and field.

### The components

An action without input to fill in uses `<PreviewConfirmDialog>` (`src/web/src/components/preview-confirm-dialog.tsx`), as in the menu above. It previews when it opens, shows the summary, the changes, who is notified and the warnings, asks for a tick and a reason to override a soft rule, executes with the preview token on confirm, and shows a Re-preview button on `preview.stale` or `preview.expired`. `title` is a command, because it also labels the confirm button; `done` is the success toast. It opens with focus on its title, so a second Enter from what opened it neither confirms nor cancels. A preview without changes has no confirm button. Pass `destructive` for actions with `Destructive = true`. Never call `executeAction` without a preview in the UI. An action the domain refuses in the entity's current state, such as renaming an archived building, is `blocked` in the menu (section 5).

An action with input uses `<FormDialog>` (`src/web/src/components/form-dialog.tsx`): the form, then the preview, in one dialog. "Back" keeps the values and closing drops them. A `validation.failed` from the preview returns to the form with the message under its field; any other problem stays on the review.

```tsx
<FormDialog
  action="rename_building"
  title={`Rename ${building.name}`}
  done="Building renamed"
  initial={{ name: building.name }}
  toInput={({ name }) => (name.trim() ? { buildingId: building.id, name } : null)} // null keeps "Review" disabled
  control={control} // or trigger={<Button>Rename</Button>} for a button that a refetch never removes
>
  {({ values, set, errors }) => (
    <TextField label="Name" value={values.name} onChange={(name) => set({ name })} error={errors.name} />
  )}
</FormDialog>
```

`errors` is keyed by the input's field names (`fieldErrors` in `src/web/src/lib/problem.ts`); a list member such as `events[0]` counts as `events`. `set` clears the errors of the values it changes; name the input field too when it differs: `set({ names }, 'events')`. Fields that need hooks, such as a query for their options, go in a component of their own, as in `src/web/src/components/webhook-create-dialog.tsx`. What the server answers only once, such as a secret, goes in a `<ShownOnceDialog>` with a `<CopyField>` (`src/web/src/components/shown-once-dialog.tsx`, `copy-field.tsx`), and never in a query cache.

### The fields of a form

Each is in `src/web/src/components/`, and takes `label`, `value`, `onChange`, `error` and an optional `hint`:

| The user enters | Field | Its value |
|---|---|---|
| One line, or several | `<TextField>`, `<TextAreaField>` | text |
| One of a fixed, short list | `<ChoiceField options={…}>` | the option's value, or `''` |
| Yes or no | `<CheckboxField>` | boolean |
| A day | `<DateField>` | `2026-07-09`, as the Api takes a `DateOnly` |
| A day with a time | `<DateTimeField>` | `2026-07-09T10:00` in the app's zone; `toMoment(value)` in `toInput` makes it a moment, or null |
| Money | `<AmountField>` | text; `toAmount(value)` in `toInput` makes it a number, or null |
| A record | `<RecordPicker list={userList} …>` | `{ id, label }`, or null |

The record picker searches on the server, so it needs a paged query (`definePagedList`). `describe` names a row, and `only` holds filters of the query, such as `{ status: ['active'] }`. When `errors` uses another name than the value, as with `user` and `userId`, pass that name to `set`.

A control that is missing here goes in a `<Field>` (`field.tsx`), which connects its label, hint and error.

### Times

Moments are in UTC in the Api and in the app's own time zone (`Settings:TimeZone`) on every page, whatever the zone of the browser. Show them with `formatDay` or `formatMoment` from `src/web/src/lib/app-time.ts`, or `<RelativeTime>`, never with `toLocaleString`. A day without a time takes `formatDate`. A review does this by itself.

For a quick entry repeated many times, such as "Add task", `<InputActionForm>` (`src/web/src/components/input-action-form.tsx`) goes straight from one input to the review, and leaves the input empty and focused after a success.

## 7. Page and route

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

3. If the page is top-level, add a line to `navItems` in `src/web/src/lib/nav.ts`, with the same permission, a lucide icon and a group. The sidebar and the breadcrumbs read it. `preload` is the list the page opens on, such as `() => invoiceList.page(firstPage)`: it loads once the user's first page has its data. Give that query an empty answer in `byThemselves` in `src/web/e2e/fixtures.ts`, because every page now asks for it. A page with record pages below it also sets `section`, such as `/invoices/`: the link then stays marked on those pages, and they get a breadcrumb back to it.
4. Start the page with `<PageHeader>` (`src/web/src/components/page-header.tsx`). It holds the only `<h1>`; children go beside the title, `actions` at the other end of the row. Show a status with `<StatusBadge>` (`src/web/src/components/status-badge.tsx`). A record page needs no back link.

   ```tsx
   usePageTitle(invoice?.number ?? 'Invoice') // names the tab and the last breadcrumb

   <PageHeader title={invoice.number} actions={<ActionMenu label={`Actions for ${invoice.number}`} items={[…]} />}>
     <StatusBadge tone="success">paid</StatusBadge>
   </PageHeader>
   ```

5. Add the aggregate to `recordTypes` in `src/web/src/lib/records.ts`: its label, its read permission and the path of its page. The Activity page filters by it and links to it.
6. On links from a list to a record, pass the list's search along, as `buildings-page.tsx` does with `state={{ listSearch: … }}`. The breadcrumb then leads back to the filtered list.

### Hide what the user may not do

`useCan()` (`src/web/src/lib/session-context.ts`) says whether the signed-in user has a permission. Put every menu item, button and form that starts an action behind its action's permission:

```tsx
const can = useCan()

items={[can('buildings.manage') && archiveBuildingItem(building)]}
```

In a table cell, call it in a small component rendered by the cell, so `columns` can stay at module scope (`RowActions` in `src/web/src/pages/webhooks-page.tsx`). This is for convenience only: the Api checks every call, and a missed item ends in `auth.forbidden`. `<SessionGate>` renders the app only for a signed-in user, and a session that ends leads back to the sign-in page, so a page handles neither.

When the records of a type belong to access groups, the page also needs a group picker, a filter and an empty state: see the web app step of `skill:add-access-groups`.

## 8. Components and styling

- Check what is installed in `src/web/src/components/ui/` first. Add a missing component with `npx shadcn@latest add <component>`, run from `src/web`. Never edit files in `src/web/src/components/ui/`; compose on top in `src/web/src/components/`.
- Follow `skill:shadcn` for component choice and composition (Field/FieldGroup for forms, `Empty`, `Alert`, `Badge`, `size-*`, `data-icon` on icons in buttons, `gap-*` rather than `space-y-*` in new markup). Its context command `npx shadcn@latest info --json` only works from `src/web`, where `components.json` is.
- The `shadcn` MCP server starts at the repo root, where there is no `components.json`. Pass `registries: ["@shadcn"]` to its search and list tools.
- Tailwind semantic tokens only (`bg-background`, `text-muted-foreground`, `text-destructive`). No custom CSS and no raw colors.
- Use `toast` from `sonner` for success messages; the dialogs already toast on execute. A button that waits on the server is a `<PendingButton>` (`src/web/src/components/pending-button.tsx`), which keeps its width. A button with only an icon gets a `<Hint>` (`src/web/src/components/hint.tsx`) besides its `aria-label`.

## 9. Verify

Write a browser test for the page in `src/web/e2e/<aggregate>.spec.ts`; `src/web/e2e/buildings.spec.ts` and `src/web/e2e/dialogs.spec.ts` are the worked examples. Import `test` and `expect` from `src/web/e2e/fixtures.ts`, not from Playwright: that `test` mocks the Api, signs in `alice` as an administrator, and fails on a request without a mock or an error in the console.

```ts
test('voids an invoice from its menu', async ({ page, api }) => {
  api.onQuery('list_invoices', [{ id, number: 'INV-1', status: 'paid' }])
  api.onAction('void_invoice') // a default preview with one change; execute answers {}

  await page.goto('/invoices')
  await page.getByRole('button', { name: 'Actions for INV-1' }).click()
  await page.getByRole('menuitem', { name: 'Void' }).click()
  await page.getByRole('dialog').getByRole('button', { name: 'Void INV-1' }).click()

  await expect(page.getByText('Invoice voided')).toBeVisible()
  expect(api.calls.map((c) => c.phase)).toEqual(['preview', 'execute'])
  await expectAccessible(page)
})
```

A paged query is mocked with one page, `api.onQuery('list_buildings', pageOf(rows))`, or with a function that answers each request by its input, as in `src/web/e2e/paged-lists.spec.ts`; `api.inputs(name)` lists what was asked for. The shared behaviour of paged lists is tested there, so a page's own test checks its filters and sorts. A list with `prefetch` and at most 5 rows also asks for the records of those rows, so mock that query as well (`mockHousing` in `src/web/e2e/buildings.spec.ts`), and count requests by their input rather than in total.

`api.onAction(name, { preview, execute, executeDelayMs })` sets the answers; `problem(status, code, details)` makes one fail, and a list of execute answers is used in turn. Run the accessibility check in both themes with `test.use({ colorScheme })`. Use `api.signInAs({ … })` to be a user with fewer permissions, `await api.connected()`, a wait until `api.queried(name)` counts the refetch that connecting starts, and then `api.change(type, id)` to send a live update, and `phone` with `expectNoSidewaysScroll` for the small screen. While a dialog is open, the rest of the page is hidden from `getByRole`; pass `includeHidden: true` to look at it. A violation is a fault in the page: fix it there, and never exclude it from the check.

While you work, from `src/web`, run the checks for your page only:

```bash
npm run typecheck
npm run test:e2e -- e2e/<aggregate>.spec.ts
```

The browser tests take a free port, so two checkouts can run them at the same time. On a small machine that makes both slow, and a test that waits for something can then fail.

Then run `scripts/verify.sh` once from the repository root; it runs every browser test and must print `VERIFY OK`. To click through, run `dotnet run --project src/AppTemplate.AppHost` and open the `web` resource's URL from the Aspire dashboard (`http://localhost:15165`). Sign in with any name; sign in again as a viewer, and with no roles, to see the page as those users do. Vite proxies `/api` and `/mcp` to the Api.
