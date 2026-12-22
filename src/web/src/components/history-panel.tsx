import { useState } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { historyOf, type HistoryItem } from '@/api/queries'
import { HistoryEntry } from '@/components/history-entry'
import { Loading, QueryError } from '@/components/load-state'
import { Button } from '@/components/ui/button'

export type HistoryFilter = { key: string; value: string }

type Props = {
  aggregateType: string
  aggregateId: string
  filter?: HistoryFilter
  /** Fetch only while the panel is open. */
  enabled: boolean
}

function matches(entry: HistoryItem, filter: HistoryFilter) {
  const value = (entry.payload as Record<string, unknown> | null)?.[filter.key]
  return value !== undefined && String(value).toLowerCase() === filter.value.toLowerCase()
}

/** The business history of one aggregate, newest first, from get_history. */
export function HistoryPanel({ aggregateType, aggregateId, filter, enabled }: Props) {
  const [showAll, setShowAll] = useState(false)
  const query = useInfiniteQuery({ ...historyOf(aggregateType, aggregateId), enabled })

  if (query.error) {
    // After a failed "Load more", only the missing page is asked for again.
    return <QueryError error={query.error} onRetry={query.isFetchNextPageError ? query.fetchNextPage : query.refetch} />
  }
  if (query.isPending) return <Loading />

  const all = query.data.pages.flat()
  const filtered = filter && !showAll
  const entries = filtered ? all.filter((e) => matches(e, filter)) : all

  return (
    <div className="space-y-4">
      {filter && !showAll && (
        <p className="text-sm text-muted-foreground">
          Showing entries for this task —{' '}
          <Button variant="link" className="h-auto p-0" onClick={() => setShowAll(true)}>
            show all
          </Button>
        </p>
      )}
      {entries.length === 0 && !query.hasNextPage && <p className="text-muted-foreground">No history recorded yet.</p>}
      <ol className="space-y-3">
        {entries.map((entry) => (
          <HistoryEntry key={entry.id} entry={entry} />
        ))}
      </ol>
      {query.hasNextPage && (
        <Button variant="outline" onClick={() => void query.fetchNextPage()} disabled={query.isFetchingNextPage}>
          Load more
        </Button>
      )}
    </div>
  )
}
