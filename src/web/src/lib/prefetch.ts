import type { FetchQueryOptions, QueryClient, QueryKey } from '@tanstack/react-query'
import type { BatchRecordDefinition, CacheMeta, RecordDefinition } from '@/api/queries'
import { isBackground } from '@/lib/background'
import { BATCH_SIZE, PREFETCH_AT_ONCE, REFETCH_EVERY_MS } from '@/lib/cache-config'
import type { Freshness } from '@/lib/freshness'

/** What a definition in `src/web/src/api` gives, whatever its data is. */
export type AnyQuery = { queryKey: QueryKey; queryFn?: unknown; meta?: CacheMeta }

/** Loads data before it is asked for. Nothing is loaded that is already fresh, or while changes would not reach the page. */
export type Prefetcher = {
  /** The user points at it: at once, whatever else is loading. */
  now(query: AnyQuery): void
  /** The user may want it: in turn, a few at a time, and only while somebody is at the page. */
  later(scope: object, queries: AnyQuery[]): void
  /**
   * The records of a list's rows, as `later`; in one request when the definition can. A record that keeps changing is
   * loaded again at most once in a while. A scope asks with one definition only.
   */
  details<T extends { id: string }>(scope: object, definition: RecordDefinition<T> | BatchRecordDefinition<T>, ids: string[]): void
  /** The page or list that asked is gone: forgets what still waits for it. */
  leave(scope: object): void
}

type Asked = {
  /** When each record was last asked for. */
  at: Map<string, number>
  /** Records to ask for again once that was long enough ago. */
  again: Set<string>
  timer?: ReturnType<typeof setTimeout>
}

export function createPrefetcher(client: QueryClient, freshness: Freshness, isUnattended: () => boolean = isBackground): Prefetcher {
  let queue: { scope: object; run: () => Promise<void> }[] = []
  let running = 0
  const asked = new Map<object, Asked>()
  /** Records in a batch request that is running. The cache does not know about those. */
  const inBatch = new Set<string>()

  const load = (query: AnyQuery) => client.prefetchQuery(query as FetchQueryOptions)
  const mayLoad = () => freshness.isFollowing() && !isUnattended()

  function add(scope: object, runs: (() => Promise<void>)[]) {
    if (!mayLoad()) return
    queue.push(...runs.map((run) => ({ scope, run })))
    next()
  }

  function next() {
    while (running < PREFETCH_AT_ONCE) {
      const job = queue.shift()
      if (!job) return
      if (!mayLoad()) continue
      running++
      void job.run().finally(() => {
        running--
        next()
      })
    }
  }

  /** Neither fresh nor on its way. */
  function isMissing({ queryKey }: AnyQuery) {
    const query = client.getQueryCache().find({ queryKey, exact: true })
    return !query || (query.state.fetchStatus === 'idle' && query.isStaleByTime(freshness.staleTime(query)))
  }

  async function loadMany<T extends { id: string }>({ type, query, readMany }: BatchRecordDefinition<T>, wanted: string[]) {
    // Some may have been opened while this waited for its turn.
    const ids = wanted.filter((id) => isMissing(query(id)) && !inBatch.has(`${type}/${id}`))
    if (ids.length === 0) return
    for (const id of ids) inBatch.add(`${type}/${id}`)
    const mark = freshness.mark()
    const startedAt = Date.now()
    // Nobody asked for it, so nobody hears that it failed. Opening the record asks again.
    const records = await readMany(ids).catch(() => [])
    for (const id of ids) inBatch.delete(`${type}/${id}`)
    for (const record of records) {
      const options = client.defaultQueryOptions(query(record.id))
      // Changed meanwhile, or something else that it shows, so this may be how it was before.
      if (freshness.changedSince(mark, type, record.id) || options.meta?.alsoShows?.some((other) => freshness.changedSince(mark, other))) continue
      const known = client.getQueryCache().find({ queryKey: options.queryKey, exact: true })
      if (known && (known.state.fetchStatus !== 'idle' || known.state.dataUpdatedAt >= startedAt)) continue
      // Not setQueryData: the query would lack its function and its meta, and a change could not find or refetch it.
      client.getQueryCache().build(client, options).setData(record)
    }
  }

  function details<T extends { id: string }>(scope: object, definition: RecordDefinition<T> | BatchRecordDefinition<T>, ids: string[]) {
    if (!mayLoad()) return
    let mine = asked.get(scope)
    if (!mine) asked.set(scope, (mine = { at: new Map(), again: new Set() }))
    const { at, again } = mine

    const now = Date.now()
    const due: string[] = []
    let wait = REFETCH_EVERY_MS
    for (const id of ids.filter((id) => isMissing(definition.query(id)))) {
      const left = (at.get(id) ?? -Infinity) + REFETCH_EVERY_MS - now
      if (left > 0 || inBatch.has(`${definition.type}/${id}`)) {
        again.add(id)
        if (left > 0) wait = Math.min(wait, left)
      } else {
        at.set(id, now)
        due.push(id)
      }
    }
    if (again.size > 0) {
      mine.timer ??= setTimeout(() => {
        mine.timer = undefined
        const early = [...again]
        again.clear()
        details(scope, definition, early)
      }, wait)
    }

    if ('readMany' in definition) {
      const batches = Array.from({ length: Math.ceil(due.length / BATCH_SIZE) }, (_, i) => due.slice(i * BATCH_SIZE, (i + 1) * BATCH_SIZE))
      add(scope, batches.map((batch) => () => loadMany(definition, batch)))
    } else {
      add(scope, due.map((id) => () => load(definition.query(id))))
    }
  }

  return {
    now: (query) => {
      if (freshness.isFollowing()) void load(query)
    },
    later: (scope, queries) => add(scope, queries.map((query) => () => load(query))),
    details,
    leave: (scope) => {
      queue = queue.filter((job) => job.scope !== scope)
      clearTimeout(asked.get(scope)?.timer)
      asked.delete(scope)
    },
  }
}
