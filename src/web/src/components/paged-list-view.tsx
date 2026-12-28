import { useMemo, useRef, useState, type ReactNode } from 'react'
import type { QueryInput } from '@/api/actions'
import type { PagedListDefinition } from '@/api/queries'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { ListToolbar, type ToolbarFilter } from '@/components/list-toolbar'
import { NoMatch } from '@/components/no-match'
import { Pager } from '@/components/pager'
import { QueryView } from '@/components/query-view'
import { ListSkeleton } from '@/components/skeletons'
import { useHiddenColumns } from '@/hooks/use-hidden-columns'
import { useKeepFocus } from '@/hooks/use-keep-focus'
import { useListPrefetch, type ListPrefetch } from '@/hooks/use-list-prefetch'
import { useMarkedBy, type ChangesOf } from '@/hooks/use-marked-by'
import { usePagedList } from '@/hooks/use-paged-list'
import { useRowMarks } from '@/hooks/use-row-marks'
import { columnId, hideableColumns } from '@/lib/columns'
import { isFiltered, MAX_SEARCH, nextSort, SMALL_LIST } from '@/lib/list-state'
import { lastPage, rangeText, type PagedFilter, type PagedQueryName, type PagedRow, type PagedSorts } from '@/lib/paged-list'
import { isFromStore } from '@/lib/stored-pages'

type Props<N extends PagedQueryName> = {
  /** Names the list in this browser's settings, such as its hidden columns. */
  id: string
  /** Plural, lower case: "No users match". */
  noun: string
  searchLabel: string
  /** The query, from `src/web/src/api`. */
  list: PagedListDefinition<N>
  /** Keep `columns`, `filters` and `sorts` at module scope: they make up the list's settings. */
  columns: DataTableColumn<PagedRow<N>>[]
  /** Each is a filter of the query: its id is a field of the input, and its options are values of that field. */
  filters: PagedFilter<N>[]
  /** For each column that can be sorted, by its id, the query's own name for that sort. */
  sorts: PagedSorts<N>
  /** What the page fixes, such as the building whose homes it lists. The query's definition names these fields in `within`. */
  only?: Partial<QueryInput<N>>
  /** For the second list of a page: goes before its parameters in the address, so that each list has a search of its own. */
  prefix?: string
  /** Whose history says who changed a row, when that is not the row's own. Keep it at module scope. */
  changesOf?: ChangesOf
  /** Shows the toolbar also above few rows or none: for a list that leaves rows out until a filter asks for them. */
  alwaysToolbar?: boolean
  /** Shown when there are no rows at all: an `<EmptyState>` with the way to create the first one. */
  empty: ReactNode
  /** The record a row opens, to load it before it is asked for. The next page is always loaded ahead. */
  prefetch?: ListPrefetch
}

/**
 * A list that the server searches, filters, sorts and pages. It runs the query itself, because what the query asks for
 * is what the list shows. The search, filters, sort and page live in the address; the hidden columns in this browser.
 * A list of at most `SMALL_LIST` rows shows no toolbar until one of them is in use.
 */
export function PagedListView<N extends PagedQueryName>({
  id,
  noun,
  searchLabel,
  list: definition,
  columns,
  filters,
  sorts,
  only,
  prefix,
  changesOf,
  alwaysToolbar = false,
  empty,
  prefetch,
}: Props<N>) {
  const { state, set, reset, answer, stale, fetching, updatedAt, next } = usePagedList({ list: definition, filters, sorts, only, prefix })
  const hideable = useMemo(() => hideableColumns(columns), [columns])
  const [hidden, setHidden] = useHiddenColumns(id, hideable)
  const tableColumns = useMemo(
    () => columns.map((column) => (columnId(column) in sorts ? column : { ...column, enableSorting: false })),
    [columns, sorts],
  )
  const list = useRef<HTMLDivElement>(null)
  const search = useRef<HTMLInputElement>(null)
  const keepFocus = useKeepFocus(list)

  const loaded = answer.data
  const items = loaded?.items
  const ids = useMemo(() => items?.map((row) => row.id) ?? [], [items])
  const intent = useListPrefetch({
    ids,
    total: loaded?.total ?? 0,
    filtered: loaded?.filtered ?? false,
    stale,
    updatedAt,
    prefetch,
    next,
  })
  // Rows from an earlier visit are not compared with those of now: after a night, most of them would be highlighted.
  const isStored = isFromStore(updatedAt)
  const marked = useRowMarks(
    useMemo(
      () =>
        loaded && {
          question: isStored ? 'an earlier visit' : loaded.question,
          rows: loaded.items,
          paging: { page: loaded.page, total: loaded.total },
        },
      [isStored, loaded],
    ),
    fetching,
  )
  const markedBy = useMarkedBy(marked, changesOf ?? definition)

  // With little to search the toolbar only distracts. Once it is there it stays until the list turns out to be empty,
  // also when a request fails: someone may be typing in it.
  const emptyList = loaded?.total === 0 && !loaded.filtered
  const [toolbar, setToolbar] = useState(false)
  const showToolbar = alwaysToolbar || (!emptyList && (toolbar || isFiltered(state) || hidden.length > 0 || (loaded?.total ?? 0) > SMALL_LIST))
  if (toolbar !== showToolbar) setToolbar(showToolbar)
  const toolbarFilters = (filters as unknown as ToolbarFilter[]).map((filter) => ({
    ...filter,
    options: filter.options.map((option) => ({ ...option, count: loaded?.counts[filter.id]?.[option.value] })),
  }))

  const clear = () => {
    reset()
    search.current?.focus()
  }
  const goTo = (page: number) => {
    set({ page })
    // The pager is below the rows, so the next page would otherwise start at its end.
    if (list.current && list.current.getBoundingClientRect().top < 0) list.current.scrollIntoView({ block: 'start' })
  }

  return (
    <div ref={list} tabIndex={-1} className="flex flex-col gap-3" {...keepFocus}>
      {showToolbar && (
        <ListToolbar
          searchLabel={searchLabel}
          maxSearch={MAX_SEARCH}
          state={state}
          set={set}
          reset={clear}
          filters={toolbarFilters}
          summary={loaded ? rangeText(loaded) : ''}
          columns={hideable}
          hidden={hidden}
          onHidden={setHidden}
          searchRef={search}
        />
      )}
      <QueryView query={answer} skeleton={<ListSkeleton columns={columns} />}>
        {(page) =>
          page.total === 0 ? (
            page.filtered ? (
              <NoMatch noun={noun} onClear={clear} />
            ) : (
              empty
            )
          ) : (
            <>
              <DataTable
                columns={tableColumns}
                data={page.items}
                sort={state.sort}
                onSort={(column) => set({ sort: nextSort(state.sort, column) })}
                hidden={hidden}
                stale={stale}
                sortedByServer
                marked={marked}
                markedBy={markedBy}
                intent={intent}
              />
              <Pager page={state.page} last={lastPage(page.total)} onPage={goTo} />
            </>
          )
        }
      </QueryView>
    </div>
  )
}
