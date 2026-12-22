import { useEffect, useState } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { historyOf, type HistoryItem } from '@/api/queries'
import { HistoryEntry } from '@/components/history-entry'
import { Loading, QueryError } from '@/components/load-state'
import { Button } from '@/components/ui/button'
import { isBackground } from '@/lib/background'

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
  // One page more than is shown is loaded, so that "Load more" has it at once.
  const [shown, setShown] = useState(1)
  const query = useInfiniteQuery({ ...historyOf(aggregateType, aggregateId), enabled })
  const { fetchNextPage, isFetchNextPageError: nextFailed } = query
  const pages = query.data?.pages ?? []

  const loadAhead = enabled && pages.length === shown && query.hasNextPage && !query.isFetching && !nextFailed
  useEffect(() => {
    if (loadAhead && !isBackground()) void fetchNextPage()
  }, [loadAhead, fetchNextPage])

  if (query.isPending) return <Loading />
  if (!query.data) return query.error && <QueryError error={query.error} onRetry={query.refetch} />

  const all = pages.slice(0, shown).flat()
  const filtered = filter && !showAll
  const entries = filtered ? all.filter((e) => matches(e, filter)) : all
  // A page asked for ahead can turn out to be empty.
  const hasMore = query.hasNextPage || pages.slice(shown).some((page) => page.length > 0)
  const waiting = shown > pages.length

  const showMore = () => {
    setShown(shown + 1)
    if (pages.length === shown && !query.isFetchingNextPage) void fetchNextPage()
  }

  return (
    <div className="space-y-4">
      {query.error && !nextFailed && <QueryError error={query.error} onRetry={query.refetch} />}
      {filter && !showAll && (
        <p className="text-sm text-muted-foreground">
          Showing entries for this task —{' '}
          <Button variant="link" className="h-auto p-0" onClick={() => setShowAll(true)}>
            show all
          </Button>
        </p>
      )}
      {entries.length === 0 && !hasMore && <p className="text-muted-foreground">No history recorded yet.</p>}
      <ol className="space-y-3">
        {entries.map((entry) => (
          <HistoryEntry key={entry.id} entry={entry} />
        ))}
      </ol>
      {query.error && nextFailed && waiting ? (
        // Only the missing page is asked for again.
        <QueryError error={query.error} onRetry={fetchNextPage} />
      ) : (
        hasMore && (
          <Button variant="outline" onClick={showMore} disabled={waiting}>
            Load more
          </Button>
        )
      )}
    </div>
  )
}
