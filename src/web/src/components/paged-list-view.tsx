import { useMemo, useRef, useState, type ReactNode } from 'react'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { ListToolbar, type ToolbarFilter } from '@/components/list-toolbar'
import { NoMatch } from '@/components/no-match'
import { Pager } from '@/components/pager'
import { QueryView } from '@/components/query-view'
import { ListSkeleton } from '@/components/skeletons'
import { useHiddenColumns } from '@/hooks/use-hidden-columns'
import { useKeepFocus } from '@/hooks/use-keep-focus'
import { usePagedList } from '@/hooks/use-paged-list'
import { useRowMarks } from '@/hooks/use-row-marks'
import { columnId, hideableColumns } from '@/lib/columns'
import { isFiltered, MAX_SEARCH, nextSort } from '@/lib/list-state'
import { lastPage, rangeText, type PagedFilter, type PagedQueryName, type PagedRow, type PagedSorts } from '@/lib/paged-list'

type Props<N extends PagedQueryName> = {
  /** Names the list in this browser's settings, such as its hidden columns. */
  id: string
  /** Plural, lower case: "No users match". */
  noun: string
  searchLabel: string
  query: N
  /** The first part of the query's key, such as `users`. */
  queryKey: string
  /** Keep `columns`, `filters` and `sorts` at module scope: they make up the list's settings. */
  columns: DataTableColumn<PagedRow<N>>[]
  /** Each is a filter of the query: its id is a field of the input, and its options are values of that field. */
  filters: PagedFilter<N>[]
  /** For each column that can be sorted, by its id, the query's own name for that sort. */
  sorts: PagedSorts<N>
  /** Shown when there are no rows at all: an `<EmptyState>` with the way to create the first one. */
  empty: ReactNode
}

/**
 * A list that the server searches, filters, sorts and pages. It runs the query itself, because what the query asks for
 * is what the list shows. The search, filters, sort and page live in the address; the hidden columns in this browser.
 */
export function PagedListView<N extends PagedQueryName>({
  id,
  noun,
  searchLabel,
  query,
  queryKey,
  columns,
  filters,
  sorts,
  empty,
}: Props<N>) {
  const { state, set, reset, answer, stale, fetching } = usePagedList({ query, queryKey, filters, sorts })
  const hideable = useMemo(() => hideableColumns(columns), [columns])
  const [hidden, setHidden] = useHiddenColumns(id, hideable)
  const tableColumns = useMemo(
    () => columns.map((column) => (columnId(column) in sorts ? column : { ...column, enableSorting: false })),
    [columns, sorts],
  )
  const list = useRef<HTMLDivElement>(null)
  const search = useRef<HTMLInputElement>(null)
  const keepFocus = useKeepFocus(list)

  const loaded = answer.data && 'data' in answer.data ? answer.data.data : undefined
  const marked = useRowMarks(
    useMemo(
      () => loaded && { question: loaded.question, rows: loaded.items, paging: { page: loaded.page, total: loaded.total } },
      [loaded],
    ),
    fetching,
  )
  // Without anything to search the toolbar only distracts. Once it is there it stays until the list turns out to be
  // empty, also when a request fails: someone may be typing in it.
  const emptyList = loaded?.total === 0 && !loaded.filtered
  const [toolbar, setToolbar] = useState(false)
  const showToolbar = !emptyList && (toolbar || !!loaded || !!answer.error || isFiltered(state))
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
              />
              <Pager page={state.page} last={lastPage(page.total)} onPage={goTo} />
            </>
          )
        }
      </QueryView>
    </div>
  )
}
