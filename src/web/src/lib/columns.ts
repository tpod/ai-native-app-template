/** The id TanStack gives a column: its `id`, or else its `accessorKey`. */
export function columnId(column: { id?: string; accessorKey?: unknown }): string {
  return column.id ?? (column.accessorKey ? String(column.accessorKey) : '')
}

/** The columns that may be hidden. The first one names the row, and one without a header text could not be named in a menu. */
export function hideableColumns(columns: { id?: string; accessorKey?: unknown; header?: unknown }[]) {
  return columns.slice(1).flatMap((c) => (typeof c.header === 'string' && c.header !== '' ? [{ id: columnId(c), label: c.header }] : []))
}
