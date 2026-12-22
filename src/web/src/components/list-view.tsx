import { useMemo, useRef, useState, type ReactNode } from 'react'
import { SearchXIcon } from 'lucide-react'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { ListToolbar } from '@/components/list-toolbar'
import { Button } from '@/components/ui/button'
import { useListState } from '@/hooks/use-list-state'
import { columnId } from '@/lib/columns'
import { readHidden, writeHidden } from '@/lib/hidden-columns'
import { countOptions, filterRows, nextSort, type ListConfig, type ListFilter } from '@/lib/list-state'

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
  stale,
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
  // The first column names the row, and a column without a header text could not be named in the menu.
  const hideable = useMemo(
    () =>
      columns
        .slice(1)
        .filter((c) => typeof c.header === 'string' && c.header !== '')
        .map((c) => ({ id: columnId(c), label: c.header as string })),
    [columns],
  )
  const { state, set, reset } = useListState(config)
  const [hidden, setHidden] = useState(() => readHidden(id, hideable.map((c) => c.id)))
  const search = useRef<HTMLInputElement>(null)

  const shown = useMemo(() => filterRows(rows, state, config), [rows, state, config])
  const toolbarFilters = useMemo(
    () =>
      filters.map((filter) => {
        const counts = countOptions(rows, state, config, filter.id)
        return { ...filter, options: filter.options.map((o) => ({ ...o, count: counts[o.value] })) }
      }),
    [filters, rows, state, config],
  )

  if (rows.length === 0) return empty

  const clear = () => {
    reset()
    search.current?.focus()
  }

  return (
    <div className="flex flex-col gap-3">
      <ListToolbar
        searchLabel={searchLabel}
        state={state}
        set={set}
        reset={clear}
        filters={toolbarFilters}
        shown={shown.length}
        total={rows.length}
        columns={hideable}
        hidden={hidden}
        onHidden={(next) => {
          setHidden(next)
          writeHidden(id, next)
        }}
        searchRef={search}
      />
      {shown.length === 0 ? (
        <EmptyState
          icon={SearchXIcon}
          title={`No ${noun} match`}
          description="Try another search, or clear the filters."
          action={
            <Button variant="outline" onClick={clear}>
              Clear filters
            </Button>
          }
        />
      ) : (
        <DataTable
          columns={columns}
          data={shown}
          sort={state.sort}
          onSort={(column) => set({ sort: nextSort(state.sort, column) })}
          hidden={hidden}
          stale={stale}
        />
      )}
    </div>
  )
}
