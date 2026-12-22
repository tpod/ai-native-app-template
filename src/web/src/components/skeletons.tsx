import { Skeleton } from '@/components/ui/skeleton'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'

const ROWS = 5

/** A list that is still loading, shaped by its columns. Hidden from screen readers: `QueryView` says "Loading". */
export function ListSkeleton({ columns }: { columns: { header?: unknown }[] }) {
  return (
    <div aria-hidden className="rounded-lg border">
      <Table>
        <TableHeader>
          <TableRow>
            {columns.map((column, i) => (
              <TableHead key={i}>{typeof column.header === 'string' ? column.header : ''}</TableHead>
            ))}
          </TableRow>
        </TableHeader>
        <TableBody>
          {Array.from({ length: ROWS }, (_, row) => (
            <TableRow key={row}>
              {columns.map((_, i) => (
                <TableCell key={i} className="h-11">
                  <Skeleton className={i === 0 ? 'h-4 w-40' : 'h-4 w-16'} />
                </TableCell>
              ))}
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  )
}

/** A record page that is still loading: its heading, a form and a table. */
export function DetailSkeleton() {
  return (
    <div aria-hidden className="flex flex-col gap-6">
      <Skeleton className="h-8 w-64" />
      <Skeleton className="h-9 w-full max-w-sm" />
      <Skeleton className="h-40 w-full" />
    </div>
  )
}
