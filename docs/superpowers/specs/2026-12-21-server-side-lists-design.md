# Server-side lists: design

Date: 2026-12-21. Status: approved on 2026-12-22. Both parts are built. The command menu was dropped on 2026-12-22 **(user)**, and with it its search.

Items marked **(user)** were decided by the user on 2026-12-21. Items marked **(my call)** were settled by the author and are open to correction.

This replaces the `list_projects` and `DataTable` points under "Lists and prefetch" in `2026-12-18-live-updates-design.md`. The rest of phase 2 there is unchanged and still not built.

## Intent

Lists load in full today, so they get slower as an app grows, and a runtime agent receives every row. Every list in an app built from this template should be able to follow one pattern for paging, search, filters, sorting and filter counts **(user)**. It must not be something special for Projects.

The readers are the coding agents who add lists, the runtime agents who call them as MCP tools, and the people who use the pages.

## Goals

- An author declares what can be searched, filtered and sorted. Shared code does paging, a stable order, limits and counts.
- `list_projects` and `list_users` use it.
- An agent can tell from the tool description and the result that it holds one page, not everything.
- `total` and `counts` never include records the caller may not see.
- The web part fits the list toolkit from `2026-12-21-shared-ux-base-design.md`, without changing how a page declares its columns and filters.

## Non-goals

- Phase 2 cache work: query keys, prefetch, `staleTime`, `get_projects`.
- Changing `get_history` or `list_outbox_deliveries`.
- Full-text search, ranking, typo tolerance and search indexes.
- Letting the user choose a page size, infinite scrolling, and export.
- A general filter language in the input.

## Anti-goals

- **A silent first page.** An agent that believes 25 projects are all projects gives wrong answers without any error.
- **A definition that must fit everything.** An unusual list writes its own `Run`.
- **Different results on SQLite and Postgres.** The fast tests would then prove nothing.

## Constraints

- Queries stay ordinary `IQuery<TInput, TOutput>` classes. The registry, endpoints and MCP tools do not change.
- No provider-specific SQL outside `src/AppTemplate.Api/Data`.
- The browser client is generated from OpenAPI, so all shapes must be typed there.
- `skill:remove-example` must keep working, so nothing in the framework or its tests may depend on Projects.

## Approaches

| | Trade-off |
|---|---|
| 1. Loose helpers; each query writes its own filters, sorting and counts | Least code, most freedom. Each author must get the count rule and the stable order right, and mistakes are easy to miss |
| **2. A list definition inside a normal query.** Chosen **(user)** | The error-prone parts are shared, and an unusual list can leave it out. One small class to learn |
| 3. A new query type in the action registry | Shortest per list, but it changes the registry, startup checks and OpenAPI, and unusual lists do not fit |

**Page numbers, not a cursor.** People jump between pages and want a total, and sorting by any column is hard to combine with a cursor. The cost is that rows can move between pages while someone reads. That is acceptable for lists people browse. Logs keep their cursor, because new rows would shift every page.

## Which lists are paged

The rule: a list is paged when its number of rows grows with use. It loads in full only when code or a few administrator decisions bound it.

| Query | |
|---|---|
| `list_projects`, `list_users` | Paged |
| `get_history`, `list_outbox_deliveries` | Keep `beforeId`/`afterId` |
| `list_rules`, `list_webhook_events` | In full: bounded by the code |
| `list_webhook_subscriptions` | In full: a handful, made by administrators. Its order also comes from history and is joined in memory |
| Tasks in `get_project` | In full: they are part of the aggregate |

The web toolkit keeps filtering the lists that load in full in the browser.

## The contract

### Input

Every paged query accepts these optional fields beside its own filters:

| Field | Meaning |
|---|---|
| `page` | From 1. Default 1 |
| `pageSize` | 1 to 100. Default 25 |
| `search` | Text to find, ignoring case. Trimmed; blank means no search. At most 200 characters |
| `sort` | An enum per list, with the same names as the row's fields in snake_case, such as `open_task_count` |
| `descending` | Reverses `sort`. Default false |
| `includeCounts` | Adds `counts`. Default false |

A filter is a list of values. Values of one filter combine with "or", different filters and the search with "and". Omitted or empty means no filter.

### Output

```json
{
  "items": [ … ],
  "total": 120,
  "counts": { "status": { "active": 120, "archived": 12 } }
}
```

- `total` is the number of rows that match the search and all filters, across all pages. The example is the first page of `status: ["active"]`.
- `counts` has one entry per declared filter, under the filter's input name, and one number per enum value, including those with 0. It is null unless `includeCounts` is true **(user: counts on request)**.
- An option's count respects the access groups, the search and the *other* filters, but not its own filter. It says how many rows match if only that option were chosen.
- A page beyond the last returns empty `items` with the real `total`, not an error. **(my call)**
- Rows, total and counts come from separate statements. A change in between can make them differ by a row until the next refetch.

### Errors

All are field errors in `validation.failed`: `list.page_out_of_range`, `list.page_size_out_of_range`, `list.search_too_long`, `list.search_invalid_character` (NUL, which Postgres refuses), and the usual enum error for an unknown sort or filter value. `page` also has an upper limit, so the offset cannot overflow.

### What the two queries get

| | Search | Filters | Sort (first is the default) |
|---|---|---|---|
| `list_projects` | name | `status` | `name`, `status`, `task_count`, `open_task_count` |
| `list_users` | name | `role` | `name` |

A user with two roles counts under both. A user without roles counts under the extra option `none`, which the filter also accepts, because a new user has no role and needs one **(user, 2026-12-22)**. `roles` in a row keeps the order it has today.

### This is a breaking change

- **HTTP:** the response changes from an array to an object.
- **MCP:** the result is already `{ "items": [...] }`, so the shape only gains fields. The meaning changes from all rows to one page, which gives no error.
- **`status`** changes from one value to a list, because the new toolkit allows several. It changes in the same commit instead of adding a second field beside it, so agents meet one break. **(my call)**

It follows `skill:change-action-contract`, with `!` and a `BREAKING CHANGE:` footer. For agents:

- Each paged tool's description says that it returns one page, that `total` is the full number, and to narrow with search and filters before paging.
- `McpInstructions` explains the pattern once. It also says that rows can move between pages while data changes, so reading every page is not an exact snapshot.
- Error suggestions that send an agent to a list now name the useful input: "search list_projects for the name", "list_users with role admin".

## How it is built

A query declares its list once and calls it from an ordinary `Run`:

```csharp
private static readonly ListDefinition<Project, ListProjectsInput, ProjectSort> List =
    new ListDefinition<Project, ListProjectsInput, ProjectSort>(p => p.Id)
        .Search(p => p.Name)
        .Filter(i => i.Status, p => p.Status)
        .Sort(ProjectSort.Name, p => p.Name)
        .Sort(ProjectSort.OpenTaskCount, p => p.Tasks.Count(t => !t.Done));

public async Task<OneOf<Page<ProjectSummaryDto>>> Run(ListProjectsInput input, ActionContext ctx)
    => await List.ToPage(ctx.Db.Projects.AsNoTracking(), input, ToSummary, ctx.CancellationToken);
```

The names and exact signatures are the builder's. These rules are not:

- **Stable order.** Every sort ends with the id given to the constructor. Without it, rows with equal values can repeat or go missing between pages.
- **The source comes from the caller.** A grouped type passes `….VisibleTo(ctx)`, and rows, total and counts all follow it. The existing rule stays: each query over a grouped type gets a test with a user outside the group.
- **Other conditions** that need no count, such as a date range, are a plain `Where` on the source.
- **Filters are enums**, with one overload for a single value and one for a collection such as a user's roles. Counts over open-ended values, such as an owner's id, would have no limit. **(my call)**
- **The count name comes from the input property**, so it cannot differ from the filter's name.
- **A sort value without a declaration fails** when the definition is built, not when someone first uses it.
- **Validation is shared.** A list's validator includes the common rules and adds its own. An architecture test fails when a query that returns a page lacks them.
- Sorting by nullable values is not supported yet: Postgres and SQLite place nulls differently.

### Search

One helper in `src/AppTemplate.Api/Data` searches one or more text fields for the whole text as typed. `%` and `_` are ordinary characters.

It is needed because of what EF does today, checked on both providers: `p.Name.Value.Contains(…)` does not translate, and a cast to `string` turns `citext` into plain `text`, so the search becomes case-sensitive on Postgres. It is case-sensitive on SQLite too. Lowering both sides translates on both. SQLite only lowers ASCII letters, so a test for `Å` belongs in the Postgres suite.

The search scans the table. That is fine for the sizes this template expects; a trigram index can be added later without a contract change.

### Sorting users by name

`Users.Name` becomes case-insensitive text, as `Projects.Name` is, with a migration for both providers. Today its order depends on the database's collation. Names are not unique and never identify anyone, so no existing row can conflict. **(my call)**

## The web part

It builds on part 2 of the shared UX base ("Lists and states"), whose seam is that `ListToolbar` does not know where rows come from.

- **`<PagedListView>`** is a component of its own beside `<ListView>`, and shares its toolbar and table. A page gives it the query's name, its columns and filters, and the server's name for each sort. It runs the query itself, because what the query asks for is what the list shows. A mode of `<ListView>` would have made half of its props depend on the other half. **(my call)**
- **`useListState`** also holds `page`, in the URL as `page=3`, left out for page 1. Changing the search, a filter or the sort returns to page 1.
- The URL format does not change: `sort=-openTaskCount` becomes `sort` and `descending` in the query.
- Only columns that the list's `sort` enum knows can be sorted.
- The toolbar shows "1–25 of 120" instead of "3 of 24", because the server sends no unfiltered total.
- Under the table: Previous, Next and "Page 2 of 5", made from shadcn components and hidden when there is one page.
- Pages ask for 25 rows and for counts. While another page loads, the old rows stay visible and dimmed, as today.
- **Live updates** refetch the page you are on, so rows can move in or out of it. When the page no longer exists, the app goes to the last page and replaces the URL. **(my call)**
- Rows that appear because of paging are not highlighted as changed.
- **The command menu** was dropped on 2026-12-22 **(user)**. If it comes back, it must search `list_projects` on the server as the user types: loading the list once when it opens would find only the first page.

## Delivery

1. **Api:** the shared list code, both queries, tests, migration, OpenAPI and generated client, `AGENTS.md`, `skill:add-action`, `skill:add-access-groups` and the MCP instructions. It can be built now.
2. **Web:** `<PagedListView>`, both pages and `skill:frontend-feature`. It starts when part 2 of the shared UX base is merged.

**The two merge together.** After the Api part alone, the web app would show the first page with no way to reach the rest. The Api pull request therefore contains only what keeps the web app compiling, and waits for the web pull request stacked on it. **(my call)**

## Testing

- **Fast suite, with Notes fixtures:** page limits and defaults, a page beyond the last, equal sort values across pages without repeats or gaps, search with `%` and mixed case, several values in a filter, the count rule with two filters, a collection filter, zero counts, counts left out by default, and each validation error. One grouped fixture checks that `total` and `counts` hide another group's records.
- **Feature tests** for the two queries, with `[Covers]` for the happy path and `validation.failed`.
- **Postgres suite:** search on `citext` and on plain text, letters outside ASCII, every sort, and counts, because their translation differs by provider.
- **MCP:** a paged tool returns `items`, `total` and `counts` in `structuredContent`, and its input schema marks every list field optional.
- **Web:** Vitest for the page in the URL, the return to page 1, and the move to the last page. One browser test pages, filters and reloads.
- `scripts/verify.sh` prints `VERIFY OK` for each pull request.

## Left to the builder

Class and file names, signatures, the upper limit of `page`, how rows are projected, the wording of descriptions, and the layout of the paging controls.
