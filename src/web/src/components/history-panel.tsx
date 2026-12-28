import { useEffect, useState } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { historyOf, type HistoryItem } from '@/api/queries'
import { HistoryChain } from '@/components/history-chain'
import { HistoryEntry } from '@/components/history-entry'
import { Loading, QueryError } from '@/components/load-state'
import { Button } from '@/components/ui/button'
import { isBackground } from '@/lib/background'
import { useCache } from '@/lib/cache-context'
import type { OpenChain } from '@/lib/chain'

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
export function HistoryPanel(props: Props) {
  // The chain replaces the list, which keeps its place underneath for "Back".
  // A step of a chain can lead on to another one, so "Back" goes one chain back at a time.
  const [chains, setChains] = useState<OpenChain[]>([])
  const chain = chains.at(-1)
  const showChain = (next: OpenChain) => setChains([...chains, next])
  return (
    <>
      {chain && (
        <HistoryChain
          key={`${chains.length}/${chain.correlationId}`}
          chain={chain}
          onShowChain={showChain}
          onBack={() => setChains(chains.slice(0, -1))}
        />
      )}
      <div hidden={chain !== undefined}>
        <HistoryList {...props} onShowChain={showChain} />
      </div>
    </>
  )
}

function HistoryList({
  aggregateType,
  aggregateId,
  filter,
  enabled,
  onShowChain,
}: Props & { onShowChain: (chain: OpenChain) => void }) {
  const [showAll, setShowAll] = useState(false)
  // One page more than is shown is loaded, so that "Load more" has it at once.
  const [shown, setShown] = useState(1)
  const query = useInfiniteQuery({ ...historyOf(aggregateType, aggregateId), enabled })
  const { fetchNextPage, isFetchNextPageError: nextFailed } = query
  const pages = query.data?.pages ?? []
  const { freshness } = useCache()

  // Fewer pages than shown: the history was refused for a while, and starts again with its first page.
  const loadAhead = enabled && pages.length > 0 && pages.length <= shown && query.hasNextPage && !query.isFetching && !nextFailed
  useEffect(() => {
    if (loadAhead && freshness.isFollowing() && !isBackground()) void fetchNextPage()
  }, [loadAhead, pages.length, fetchNextPage, freshness])

  if (query.isPending) return <Loading />
  if (!query.data) return query.error && <QueryError error={query.error} onRetry={query.refetch} />

  const all = pages.slice(0, shown).flat()
  const filtered = filter && !showAll
  const entries = filtered ? all.filter((e) => matches(e, filter)) : all
  // A page asked for ahead can turn out to be empty.
  const hasMore = query.hasNextPage || pages.slice(shown).some((page) => page.length > 0)
  const missing = shown > pages.length

  const showMore = () => {
    setShown(Math.min(shown, pages.length) + 1)
    if (pages.length <= shown && !query.isFetchingNextPage) void fetchNextPage()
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
          <HistoryEntry key={entry.id} entry={entry} onShowChain={onShowChain} />
        ))}
      </ol>
      {query.error && nextFailed && missing ? (
        // Only the missing page is asked for again.
        <QueryError error={query.error} onRetry={fetchNextPage} />
      ) : (
        hasMore && (
          <Button variant="outline" onClick={showMore} disabled={missing && query.isFetching}>
            Load more
          </Button>
        )
      )}
    </div>
  )
}
