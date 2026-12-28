import { useInfiniteQuery } from '@tanstack/react-query'
import { ArrowLeft } from 'lucide-react'
import { chainOf, type ChainChange } from '@/api/queries'
import { HistoryEntry } from '@/components/history-entry'
import { Loading, QueryError } from '@/components/load-state'
import { Button } from '@/components/ui/button'

/** Tailwind classes only: a chain deeper than this stays at the last step. */
const INDENT = ['', 'ml-4', 'ml-8', 'ml-12'] as const

/** How many causes lie between each entry and the start of the loaded chain. */
function depths(items: ChainChange[]) {
  const byExecution = new Map<string, number>()
  return items.map((item) => {
    const parent = item.causedBy === null ? undefined : byExecution.get(item.causedBy)
    const depth = parent === undefined ? 0 : parent + 1
    byExecution.set(item.executionId, depth)
    return depth
  })
}

/** Every change of one chain, across records, oldest first, from get_history_chain. */
export function HistoryChain({ correlationId, onBack }: { correlationId: string; onBack: () => void }) {
  const query = useInfiniteQuery(chainOf(correlationId))

  const back = (
    <Button variant="outline" size="sm" className="w-fit" onClick={onBack}>
      <ArrowLeft data-icon="inline-start" />
      Back
    </Button>
  )

  // Back stays while the chain loads or fails: the list it returns to is already loaded.
  if (!query.data)
    return (
      <div className="space-y-4">
        {back}
        {query.isPending ? <Loading /> : query.error && <QueryError error={query.error} onRetry={query.refetch} />}
      </div>
    )

  const items = query.data.pages.flatMap((page) => page.changes)
  const indent = depths(items)

  // Access can change after the history was read; an empty chain says nothing of what it held.
  if (items.length === 0)
    return (
      <div className="space-y-4">
        {back}
        <p className="text-sm text-muted-foreground">No changes of this chain to show.</p>
      </div>
    )

  return (
    <div className="space-y-4">
      {back}
      <p className="text-sm text-muted-foreground">Each change below was set off by the one it is indented under.</p>
      {query.error && <QueryError error={query.error} onRetry={query.refetch} />}
      <ol className="space-y-3">
        {items.map((item, i) => {
          const className = INDENT[Math.min(indent[i], INDENT.length - 1)]
          return !item.hidden ? (
            item.entries.map(({ change, recordName }) => (
              <HistoryEntry
                key={change.id}
                entry={change}
                className={className}
                record={recordName && <span className="text-muted-foreground">{recordName}</span>}
              />
            ))
          ) : (
            <li
              key={item.id}
              className={`rounded-lg border border-dashed p-4 text-sm text-muted-foreground ${className}`}
            >
              A change you don't have access to
            </li>
          )
        })}
      </ol>
      {query.hasNextPage && (
        <Button variant="outline" onClick={() => void query.fetchNextPage()} disabled={query.isFetchingNextPage}>
          Load more
        </Button>
      )}
    </div>
  )
}
