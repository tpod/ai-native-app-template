import { useMemo, useRef, type ReactNode } from 'react'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { ListToolbar } from '@/components/list-toolbar'
import { NoMatch } from '@/components/no-match'
import { useHiddenColumns } from '@/hooks/use-hidden-columns'
import { useKeepFocus } from '@/hooks/use-keep-focus'
import { useListPrefetch, type ListPrefetch } from '@/hooks/use-list-prefetch'
import { useListState } from '@/hooks/use-list-state'
import { useRowMarks } from '@/hooks/use-row-marks'
import { columnId, hideableColumns } from '@/lib/columns'
import { countOptions, filterRows, isFiltered, nextSort, type ListConfig, type ListFilter } from '@/lib/list-state'
import type { Rows } from '@/lib/prefetch-plan'

type Props<T extends { id: string }> = {
  /** Names the list in this browser's settings, such as its hidden columns. */
  id: string
  /** Plural, lower case: "No users match". */
  noun: string
  searchLabel: string
  /** Keep `columns`, `searchIn` and `filters` at module scope or in useMemo: they make up the list's settings. */
  columns: DataTableColumn<T>[]
  rows: T[]
  searchIn: (row: T) => readonly string[]
  filters?: ListFilter<T>[]
  /** Keeps the search out of the address, where a shared link or a log would show it. For texts that may hold a secret. */
  privateSearch?: boolean
  /** Shown when there are no rows at all: an `<EmptyState>` with the way to create the first one. */
  empty: ReactNode
  stale?: boolean
  /** The record a row opens, to load it before it is asked for. A module-scope definition from `src/web/src/api`. */
  prefetch?: ListPrefetch<Exclude<Rows, number>>
  /** When the rows were read: `dataUpdatedAt` of their query. Goes with `prefetch`. */
  updatedAt?: number
}

const noFilters: ListFilter<unknown>[] = []

/**
 * A whole list: search, filters, sort and hidden columns over rows that are all loaded. The search, filters and sort
 * live in the address; the hidden columns in this browser.
 */
export function ListView<T extends { id: string }>({
  id,
  noun,
  searchLabel,
  columns,
  rows,
  searchIn,
  filters = noFilters,
  privateSearch = false,
  empty,
  stale = false,
  prefetch,
  updatedAt = 0,
}: Props<T>) {
  const config = useMemo<ListConfig<T>>(
    () => ({
      searchIn,
      filters,
      sortable: columns.filter((c) => c.enableSorting !== false).map(columnId),
      privateSearch,
    }),
    [searchIn, filters, columns, privateSearch],
  )
  const hideable = useMemo(() => hideableColumns(columns), [columns])
  const { state, set, reset } = useListState(config)
  const [hidden, setHidden] = useHiddenColumns(id, hideable)
  const list = useRef<HTMLDivElement>(null)
  const search = useRef<HTMLInputElement>(null)
  const keepFocus = useKeepFocus(list)
  // All rows, not those shown: a row that a filter brings back has not changed.
  const marked = useRowMarks(useMemo(() => ({ question: '', rows }), [rows]))

  const shown = useMemo(() => filterRows(rows, state, config), [rows, state, config])
  const toolbarFilters = useMemo(
    () =>
      filters.map((filter) => {
        const counts = countOptions(rows, state, config, filter.id)
        return { ...filter, options: filter.options.map((o) => ({ ...o, count: counts[o.value] })) }
      }),
    [filters, rows, state, config],
  )

  const ids = useMemo(() => shown.map((row) => row.id), [shown])
  const intent = useListPrefetch({ ids, total: ids.length, filtered: isFiltered(state), stale, updatedAt, prefetch })

  if (rows.length === 0) return empty

  const clear = () => {
    reset()
    search.current?.focus()
  }

  return (
    <div ref={list} tabIndex={-1} className="flex flex-col gap-3" {...keepFocus}>
      <ListToolbar
        searchLabel={searchLabel}
        state={state}
        set={set}
        reset={clear}
        filters={toolbarFilters}
        summary={`${shown.length} of ${rows.length}`}
        columns={hideable}
        hidden={hidden}
        onHidden={setHidden}
        searchRef={search}
      />
      {shown.length === 0 ? (
        <NoMatch noun={noun} onClear={clear} />
      ) : (
        <DataTable
          columns={columns}
          data={shown}
          sort={state.sort}
          onSort={(column) => set({ sort: nextSort(state.sort, column) })}
          hidden={hidden}
          stale={stale}
          marked={marked}
          intent={intent}
        />
      )}
    </div>
  )
}
