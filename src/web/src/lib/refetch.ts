import type { Query, QueryClient } from '@tanstack/react-query'
import type { Session } from '@/api/session'

/** Previews are single-use: a refetch would replace the one the user is looking at. */
const isData = (query: Query) => query.queryKey[0] !== 'preview'

/** The request that will follow the running one of a query. Settles when that request is done too. */
const followUps = new WeakMap<Query, Promise<void>>()

/** Refetches everything on screen and marks the rest stale, as `refetchQueries` does. */
export function refetchData(client: QueryClient) {
  return refetchQueries(client, client.getQueryCache().findAll({ predicate: isData }))
}

/**
 * The data of these queries changed: refetches those on screen and marks the others stale.
 *
 * A request that is already running may have read the old data, so another one follows it. It is not cancelled: while
 * changes keep coming, a page whose requests are slow would then never load.
 *
 * @param offScreen is called with each query that is stale now and not on screen.
 */
export async function refetchQueries(client: QueryClient, queries: Query[], offScreen?: (query: Query) => void) {
  await Promise.all(
    queries.map((query) => {
      const refetch = async () => {
        const refetched = client.invalidateQueries({ queryKey: query.queryKey, exact: true }, { cancelRefetch: false })
        if (!query.isActive()) offScreen?.(query)
        await refetched
      }
      if (query.state.fetchStatus === 'idle') return refetch()

      const waiting = followUps.get(query)
      if (waiting) return waiting
      const followUp = settled(client, query).then(() => {
        // From here on the request may miss a later change, so that one needs its own.
        followUps.delete(query)
        return refetch()
      })
      followUps.set(query, followUp)
      return followUp
    }),
  )
}

/**
 * Nothing the page holds can be trusted: cancels running requests and refetches what is on screen.
 *
 * @param options.clear also drops what the user may no longer be allowed to see: at once what is not on screen, and what
 * is on screen when it cannot be read again. Dropping that at once would throw away a form someone is typing in.
 */
export async function startOver(client: QueryClient, { clear }: { clear: boolean }) {
  if (clear) client.removeQueries({ type: 'inactive', predicate: isData })
  await client.cancelQueries({ predicate: isData })
  // One by one, so that a request that hangs does not keep another one's old data on screen.
  await Promise.all(
    client.getQueryCache().findAll({ predicate: isData }).map(async (query) => {
      const only = { queryKey: query.queryKey, exact: true }
      await client.invalidateQueries(only)
      if (clear && isRecord(query) && query.state.status === 'error') await client.resetQueries(only)
    }),
  )
}

/** Without a session <SessionGate> would take down the whole app, and it only says what to show, not what the Api allows. */
const isRecord = (query: Query) => isData(query) && query.queryKey[0] !== 'session'

/**
 * Reads the session again. <SessionGate> sees the answer too, and leads to the sign-in page when it has ended.
 *
 * It goes through the query, so that a slow answer never replaces one that was asked for later.
 */
export function refreshSession(client: QueryClient, read: () => Promise<Session>): Promise<Session> {
  return client.fetchQuery({ queryKey: ['session'], queryFn: read })
}

function settled(client: QueryClient, query: Query) {
  return new Promise<void>((resolve) => {
    const stop = client.getQueryCache().subscribe((event) => {
      if (event.query !== query || (event.type !== 'removed' && query.state.fetchStatus !== 'idle')) return
      stop()
      resolve()
    })
  })
}
