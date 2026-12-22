import {
  columnVisibilityFeature,
  createSortedRowModel,
  rowSortingFeature,
  sortFn_alphanumeric,
  sortFn_basic,
  sortFn_text,
  tableFeatures,
  useTable,
  type ColumnDef,
  type RowData,
} from '@tanstack/react-table'
import { cn } from 'cn'
import { ArrowDownIcon, ArrowUpDownIcon, ArrowUpIcon } from 'lucide-react'
import { useMemo, type PointerEvent } from 'react'
import { Badge } from '@/components/ui/badge'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { FOCUS_FALLBACK } from '@/lib/focus'
import type { Sort } from '@/lib/list-state'
import type { RowIntent } from '@/lib/row-intent'

const features = tableFeatures({
  rowSortingFeature,
  columnVisibilityFeature,
  sortedRowModel: createSortedRowModel(),
  sortFns: { alphanumeric: sortFn_alphanumeric, basic: sortFn_basic, text: sortFn_text },
})

/** `numeric` aligns the column to the right from `md` up, with digits of equal width. */
export type DataTableColumn<TData extends RowData> = ColumnDef<typeof features, TData> & { numeric?: boolean }

type Props<TData extends RowData> = {
  /** Keep this reference stable (module scope or useMemo); a new array each render rebuilds the table. */
  columns: DataTableColumn<TData>[]
  data: TData[]
  /** The sort the list shows. Without it the rows keep the order they came in. */
  sort?: Sort
  /** A sort header was pressed. Without it no header can be pressed. */
  onSort?: (id: string) => void
  /** Ids of the columns not shown. */
  hidden?: string[]
  /** The rows are from the previous query while the next one loads. */
  stale?: boolean
  /** The rows already have the order of `sort`: the headers show it, and the rows stay as they are. */
  sortedByServer?: boolean
  /** Ids of the rows to highlight, from `useRowMarks`. */
  marked?: ReadonlySet<string>
  /** Who changed a highlighted row, by its id, where that is known and worth saying. */
  markedBy?: ReadonlyMap<string, string>
  /** Told when the user points at a row or acts in it, by its id. */
  intent?: RowIntent
}

const noHidden: string[] = []

const reportTo = (intent: RowIntent, id: string) => ({
  // A finger enters a row only to press it or to scroll past it.
  onPointerEnter: (event: PointerEvent) => event.pointerType === 'mouse' && intent.enter(id),
  onPointerLeave: () => intent.leave(),
  onPointerDownCapture: () => intent.act(id),
  onFocusCapture: () => intent.act(id),
})

/**
 * TanStack Table (v9) + shadcn table with sort headers. Used for every list, mostly through `<ListView>`, which keeps
 * the sort and the hidden columns.
 *
 * Below `md` each row becomes a card, so no column or row action ends up off screen: the first column is its
 * title and the others get their header as a label. The explicit roles are needed there, because a browser drops
 * the table semantics of elements that are not displayed as a table.
 */
export function DataTable<TData extends RowData & { id: string }>({
  columns,
  data,
  sort,
  onSort,
  hidden = noHidden,
  stale = false,
  sortedByServer = false,
  marked,
  markedBy,
  intent,
}: Props<TData>) {
  const state = useMemo(
    () => ({
      sorting: sort ? [sort] : [],
      columnVisibility: Object.fromEntries(hidden.map((id) => [id, false])),
    }),
    [sort, hidden],
  )
  // Keyed by id, not index: a dialog a row has open must not move to another entity when the list changes.
  const table = useTable({ features, columns, data, state, getRowId: (row) => row.id, manualSorting: sortedByServer })

  return (
    <div
      {...{ [FOCUS_FALLBACK]: '' }}
      tabIndex={-1}
      aria-busy={stale}
      className={cn('overflow-hidden rounded-lg border', stale && 'opacity-60')}
    >
      <Table role="table" className="max-md:block">
        <TableHeader role="rowgroup" className="max-md:block">
          {table.getHeaderGroups().map((group) => (
            <TableRow key={group.id} role="row" className="max-md:flex max-md:flex-wrap max-md:gap-x-4 max-md:px-2">
              {group.headers.map((header) => {
                const sorted = header.column.getIsSorted()
                const canSort = !!onSort && header.column.getCanSort()
                const { numeric } = header.column.columnDef as DataTableColumn<TData>
                return (
                  <TableHead
                    key={header.id}
                    role="columnheader"
                    // On a card only the sort buttons are of use; the cells repeat the header text.
                    className={cn(
                      'max-md:flex max-md:items-center max-md:px-0',
                      !canSort && 'max-md:sr-only',
                      numeric && 'md:text-right',
                    )}
                    aria-sort={sorted === 'asc' ? 'ascending' : sorted === 'desc' ? 'descending' : undefined}
                  >
                    {header.isPlaceholder ? null : canSort ? (
                      <button
                        type="button"
                        className="inline-flex min-h-11 items-center gap-1 hover:text-foreground"
                        onClick={() => onSort(header.column.id)}
                      >
                        <table.FlexRender header={header} />
                        {sorted === 'asc' ? (
                          <ArrowUpIcon className="size-3.5" />
                        ) : sorted === 'desc' ? (
                          <ArrowDownIcon className="size-3.5" />
                        ) : (
                          <ArrowUpDownIcon className="size-3.5 text-muted-foreground" />
                        )}
                      </button>
                    ) : (
                      <table.FlexRender header={header} />
                    )}
                  </TableHead>
                )
              })}
            </TableRow>
          ))}
        </TableHeader>
        <TableBody role="rowgroup" className="max-md:block">
          {table.getRowModel().rows.map((row) => (
            <TableRow
              key={row.id}
              role="row"
              {...(intent && reportTo(intent, row.id))}
              data-marked={marked?.has(row.id) ? '' : undefined}
              // In light, a stronger tint takes muted text below the contrast it needs. The row's own transition fades it.
              className="data-marked:bg-primary/10 dark:data-marked:bg-primary/20 max-md:flex max-md:flex-col max-md:gap-2 max-md:p-3"
            >
              {row.getVisibleCells().map((cell, i) => {
                const { header, numeric } = cell.column.columnDef as DataTableColumn<TData>
                const label = i > 0 && typeof header === 'string' ? header : ''
                return (
                  <TableCell
                    key={cell.id}
                    role="cell"
                    className={cn(
                      'h-11 max-md:h-auto max-md:p-0',
                      // The first column holds names of any length, so it is the one that gives way.
                      i === 0 && 'min-w-40 wrap-anywhere whitespace-normal',
                      numeric && 'tabular-nums md:text-right',
                      label && 'max-md:grid max-md:grid-cols-[6rem_minmax(0,1fr)] max-md:gap-2 max-md:whitespace-normal',
                    )}
                  >
                    {label && (
                      <span aria-hidden className="text-muted-foreground md:hidden">
                        {label}
                      </span>
                    )}
                    <table.FlexRender cell={cell} />
                    {i === 0 && marked?.has(row.id) && markedBy?.has(row.id) && (
                      <Badge variant="outline" className="ml-2 bg-background">
                        {markedBy.get(row.id)}
                      </Badge>
                    )}
                  </TableCell>
                )
              })}
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}
