import { QueryCache, QueryClient, type Query } from '@tanstack/react-query'
import { isRefused, problemOf } from '@/api/problem-error'
import { DROP_MS } from '@/lib/cache-config'
import { refetchInterval } from '@/lib/freshness'

/** `staleTime` says how long the data of a query counts as fresh, unless the query's definition says it itself. */
export function createQueryClient(staleTime: (query: Query) => number = () => 0): QueryClient {
  return new QueryClient({
    queryCache: new QueryCache({
      onError: (error, query) => {
        // What the user may no longer see must not stay on screen. Any other failure keeps the data it had.
        if (query.state.data !== undefined && isRefused(problemOf(error))) query.setState({ data: undefined })
      },
    }),
    defaultOptions: {
      // `always`: without it, an offline browser pauses a request instead of failing it.
      queries: {
        retry: shouldRetry,
        networkMode: 'always',
        gcTime: DROP_MS,
        staleTime: (query) => staleTime(query as unknown as Query),
        refetchInterval,
      },
      mutations: { networkMode: 'always' },
    },
  })
}

/**
 * One retry hides a blip; more only keep "Loading…" up for seconds before the error and its "Try again" button. The Api
 * gives the same answer again to what it refused.
 */
function shouldRetry(count: number, error: Error) {
  const problem = problemOf(error)
  return count < 1 && (!problem || problem.status >= 500)
}
