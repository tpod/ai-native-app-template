/** The id TanStack gives a column: its `id`, or else its `accessorKey`. */
export function columnId(column: { id?: string; accessorKey?: unknown }): string {
  return column.id ?? (column.accessorKey ? String(column.accessorKey) : '')
}
