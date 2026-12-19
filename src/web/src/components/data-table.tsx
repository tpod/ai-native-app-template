import {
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
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { FOCUS_FALLBACK } from '@/lib/focus'

const features = tableFeatures({
  rowSortingFeature,
  sortedRowModel: createSortedRowModel(),
  sortFns: { alphanumeric: sortFn_alphanumeric, basic: sortFn_basic, text: sortFn_text },
})

export type DataTableColumn<TData extends RowData> = ColumnDef<typeof features, TData>

type Props<TData extends RowData> = {
  /** Keep this reference stable (module scope or useMemo); a new array each render rebuilds the table. */
  columns: DataTableColumn<TData>[]
  data: TData[]
  emptyText?: string
  /** The rows are from the previous query while the next one loads. */
  stale?: boolean
}

/**
 * TanStack Table (v9) + shadcn table with click-to-sort headers. Used for every list.
 *
 * Below `md` each row becomes a card, so no column or row action ends up off screen: the first column is its
 * title and the others get their header as a label. The explicit roles are needed there, because a browser drops
 * the table semantics of elements that are not displayed as a table.
 */
export function DataTable<TData extends RowData & { id: string }>({
  columns,
  data,
  emptyText = 'No results.',
  stale = false,
}: Props<TData>) {
  // Keyed by id, not index: a dialog a row has open must not move to another entity when the list changes.
  const table = useTable({ features, columns, data, getRowId: (row) => row.id })

  return (
    <div
      {...{ [FOCUS_FALLBACK]: '' }}
      tabIndex={-1}
      aria-busy={stale}
      className={cn('rounded-lg border', stale && 'opacity-60')}
    >
      <Table role="table" className="max-md:block">
        <TableHeader role="rowgroup" className="max-md:block">
          {table.getHeaderGroups().map((group) => (
            <TableRow key={group.id} role="row" className="max-md:flex max-md:flex-wrap max-md:gap-x-4 max-md:px-2">
              {group.headers.map((header) => {
                const sorted = header.column.getIsSorted()
                const canSort = header.column.getCanSort()
                return (
                  <TableHead
                    key={header.id}
                    role="columnheader"
                    // On a card only the sort buttons are of use; the cells repeat the header text.
                    className={cn('max-md:flex max-md:items-center max-md:px-0', !canSort && 'max-md:sr-only')}
                    aria-sort={sorted === 'asc' ? 'ascending' : sorted === 'desc' ? 'descending' : undefined}
                  >
                    {header.isPlaceholder ? null : canSort ? (
                      <button
                        type="button"
                        className="inline-flex items-center gap-1 hover:text-foreground"
                        onClick={header.column.getToggleSortingHandler()}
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
          {table.getRowModel().rows.length === 0 ? (
            <TableRow role="row" className="max-md:block">
              <TableCell
                role="cell"
                colSpan={columns.length}
                className="h-16 text-center text-muted-foreground max-md:flex max-md:items-center max-md:justify-center"
              >
                {emptyText}
              </TableCell>
            </TableRow>
          ) : (
            table.getRowModel().rows.map((row) => (
              <TableRow key={row.id} role="row" className="max-md:flex max-md:flex-col max-md:gap-2 max-md:p-3">
                {row.getAllCells().map((cell, i) => {
                  const { header } = cell.column.columnDef
                  const label = i > 0 && typeof header === 'string' ? header : ''
                  return (
                    <TableCell
                      key={cell.id}
                      role="cell"
                      className={cn(
                        'max-md:p-0',
                        // The first column holds names of any length, so it is the one that gives way.
                        i === 0 && 'min-w-40 wrap-anywhere whitespace-normal',
                        label && 'max-md:grid max-md:grid-cols-[6rem_minmax(0,1fr)] max-md:gap-2 max-md:whitespace-normal',
                      )}
                    >
                      {label && (
                        <span aria-hidden className="text-muted-foreground md:hidden">
                          {label}
                        </span>
                      )}
                      <table.FlexRender cell={cell} />
                    </TableCell>
                  )
                })}
              </TableRow>
            ))
          )}
        </TableBody>
      </Table>
    </div>
  )
}
