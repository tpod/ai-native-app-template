import { useLayoutEffect, useRef } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { ArrowLeft } from 'lucide-react'
import { chainOf } from '@/api/queries'
import { ChainStatusBox } from '@/components/chain-status'
import { ChainTree } from '@/components/chain-tree'
import { Loading, QueryError } from '@/components/load-state'
import { Button } from '@/components/ui/button'
import type { OpenChain } from '@/lib/chain'

type Props = { chain: OpenChain; onShowChain: (chain: OpenChain) => void; onBack: () => void }

/** One chain of changes, across records, from get_history_chain: whether it is over, and what led to what. */
export function HistoryChain({ chain, onShowChain, onBack }: Props) {
  const query = useInfiniteQuery(chainOf(chain.correlationId))
  const back = useRef<HTMLButtonElement>(null)
  const changes = query.data?.pages.flatMap((page) => page.changes) ?? []
  const status = query.data?.pages.at(-1)?.status

  // The button that was pressed is gone, and the panel may be scrolled far down. A layout effect, so that the row that
  // was opened can still scroll itself into view after it.
  useLayoutEffect(() => {
    back.current?.scrollIntoView({ block: 'center' })
    back.current?.focus({ preventScroll: true })
  }, [])

  return (
    <div className="space-y-4">
      {/* Back stays while the chain loads or fails: the list it returns to is already loaded. */}
      <Button ref={back} variant="outline" size="sm" onClick={onBack}>
        <ArrowLeft data-icon="inline-start" />
        Back
      </Button>
      {query.error && <QueryError error={query.error} onRetry={query.refetch} />}
      {query.isPending && <Loading />}
      {status && <ChainStatusBox status={status} changes={changes} />}
      {changes.length > 0 && <ChainTree chain={chain} changes={changes} onShowChain={onShowChain} />}
      {/* Access can change after the history was read; an empty chain says nothing of what it held. */}
      {query.data && changes.length === 0 && <p className="text-sm text-muted-foreground">No changes of this chain to show.</p>}
      {query.hasNextPage && (
        <Button variant="outline" onClick={() => void query.fetchNextPage()} disabled={query.isFetchingNextPage}>
          Load more
        </Button>
      )}
    </div>
  )
}
