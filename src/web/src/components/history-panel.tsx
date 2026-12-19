import { useState } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { runQuery, type QueryResult } from '@/api/actions'
import { HistoryEntry } from '@/components/history-entry'
import { LoadError, Loading } from '@/components/load-state'
import { ProblemAlert } from '@/components/problem-alert'
import { Button } from '@/components/ui/button'

type Entry = QueryResult<'get_history'>[number]

export type HistoryFilter = { key: string; value: string }

type Props = {
  aggregateType: string
  aggregateId: string
  filter?: HistoryFilter
  /** Fetch only while the panel is open. */
  enabled: boolean
}

/** The page size asked of get_history. Pages run newest first; "Load more" fetches older entries. */
const PAGE_SIZE = 50

function matches(entry: Entry, filter: HistoryFilter) {
  const value = (entry.payload as Record<string, unknown> | null)?.[filter.key]
  return value !== undefined && String(value).toLowerCase() === filter.value.toLowerCase()
}

/** The business history of one aggregate, newest first, from get_history. */
export function HistoryPanel({ aggregateType, aggregateId, filter, enabled }: Props) {
  const [showAll, setShowAll] = useState(false)
  const query = useInfiniteQuery({
    queryKey: ['history', aggregateType, aggregateId],
    queryFn: ({ pageParam }) =>
      runQuery('get_history', { aggregateType, aggregateId, newestFirst: true, beforeId: pageParam, limit: PAGE_SIZE }),
    // int64 ids arrive typed as string | number from the OpenAPI schema; they are passed back unchanged.
    initialPageParam: undefined as Entry['id'] | undefined,
    getNextPageParam: (last) => ('data' in last && last.data.length === PAGE_SIZE ? last.data[last.data.length - 1].id : undefined),
    enabled,
  })

  if (query.error) {
    // After a failed "Load more", only the missing page is asked for again.
    return <LoadError error={query.error} onRetry={query.isFetchNextPageError ? query.fetchNextPage : query.refetch} />
  }
  if (query.isPending) return <Loading />

  const problem = query.data.pages.find((p) => 'problem' in p)
  if (problem && 'problem' in problem) return <ProblemAlert problem={problem.problem} />

  const all = query.data.pages.flatMap((p) => ('data' in p ? p.data : []))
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
