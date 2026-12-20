import type { Query, QueryClient } from '@tanstack/react-query'

/** Previews are single-use: a refetch would replace the one the user is looking at. */
const isData = (query: Query) => query.queryKey[0] !== 'preview'

/** Queries whose running request will be followed by another. */
const followedUp = new WeakSet<Query>()

/**
 * Something changed: refetches what is on screen and marks the rest stale.
 *
 * A request that is already running may have read the old data, so another one follows it. It is not cancelled: while
 * changes keep coming, a page whose requests are slow would then never load.
 */
export async function refetchData(client: QueryClient) {
  const queries = client.getQueryCache().findAll({ predicate: isData })
  await Promise.all(
    queries.map(async (query) => {
      if (query.state.fetchStatus !== 'idle') {
        if (followedUp.has(query)) return
        followedUp.add(query)
        await settled(client, query)
        followedUp.delete(query)
      }
      await client.invalidateQueries({ queryKey: query.queryKey, exact: true }, { cancelRefetch: false })
    }),
  )
}

/**
 * Nothing the page holds can be trusted: cancels running requests and refetches what is on screen.
 *
 * @param options.clear also drops what is not on screen, because the user may no longer be allowed to see it.
 */
export async function startOver(client: QueryClient, { clear }: { clear: boolean }) {
  if (clear) client.removeQueries({ type: 'inactive', predicate: isData })
  await client.cancelQueries({ predicate: isData })
  await client.invalidateQueries({ predicate: isData })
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
