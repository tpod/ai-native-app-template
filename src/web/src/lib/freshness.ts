import type { Query, QueryClient } from '@tanstack/react-query'
import type { Session } from '@/api/session'
import { DISCONNECTED_MS, FRESH_MS } from '@/lib/cache-config'
import { refetchData, refetchQueries, startOver } from '@/lib/refetch'

/** One changed aggregate, from the change stream or from the answer to an execute. */
export type Hint = { type: string; id: string; version: number }

/** Knows how far the cached data can be trusted, and applies changes to it. */
export type Freshness = {
  /** Changes from the stream. Skips a version that is already applied, such as the echo of this user's own change. */
  hinted(hints: Hint[]): Promise<void>
  /** This user's own change. Resolves when what is on screen has been refetched. */
  executed(aggregates: Hint[]): Promise<void>
  /** Hints may be missing, so nothing cached can be trusted. See `startOver` for `clear`. */
  reset(clear: boolean): Promise<void>
  /** The stream is there for the first time: all that was read before may be old. */
  started(): Promise<void>
  connected(connected: boolean): void
  /** Whether a change would reach this page: the stream is connected, or was a moment ago. */
  isFollowing(): boolean
  /** How long the data of this query counts as fresh. */
  staleTime(query: Pick<Query, 'queryKey'>): number
  /** A moment to compare with, for `changedSince`. */
  mark(): number
  /** Whether this record changed, any of this type without an id, or everything was reset, after the mark was taken. */
  changedSince(mark: number, type: string, id?: string): boolean
  /** Calls back for each query that became stale and is not on screen. Returns how to stop. */
  onStale(listener: (query: Query) => void): () => void
}

/** Keys without an aggregate: nothing in the change stream says when their data changes. */
const neverFresh = new Set<unknown>(['session', 'preview', 'app'])

/**
 * How often data on screen is read again although no change was reported. Being stale does not refetch what stays on
 * screen, so a missed hint would otherwise leave it old for as long as the page is open.
 */
export const refetchInterval = ({ queryKey }: Pick<Query, 'queryKey'>) => (neverFresh.has(queryKey[0]) ? false : FRESH_MS)

export function isAffected({ queryKey: [type, kind, id], meta }: Pick<Query, 'queryKey' | 'meta'>, hint: Hint): boolean {
  if (type === hint.type) return kind === 'list' || id === hint.id
  return meta?.showsAll || (meta?.alsoShows?.includes(hint.type) ?? false)
}

export function createFreshness(client: QueryClient): Freshness {
  const applied = new Map<string, number>()
  const changedAt = new Map<string, number>()
  const listeners = new Set<(query: Query) => void>()
  let now = 0
  let resetAt = 0
  let connected = false
  let lostAt = -Infinity

  const isFollowing = () => connected || Date.now() - lostAt < DISCONNECTED_MS
  const nameOf = (type: string, id = '*') => `${type}/${id}`
  const becameStale = (query: Query) => listeners.forEach((listener) => listener(query))

  async function apply(hints: Hint[]) {
    if (hints.length === 0) return
    now++
    for (const { type, id, version } of hints) {
      const name = nameOf(type, id)
      applied.set(name, Math.max(version, applied.get(name) ?? 0))
      changedAt.set(name, now)
      changedAt.set(nameOf(type), now)
    }
    const affected = client.getQueryCache().findAll({ predicate: (query) => hints.some((hint) => isAffected(query, hint)) })
    const ownId = client.getQueryData<Session>(['session'])?.user?.id
    const ownUser = hints.some(({ type, id }) => type === 'User' && id === ownId)
    await Promise.all([
      refetchQueries(client, affected, becameStale),
      // Roles are part of the user, so the session may allow something else now.
      ownUser && client.invalidateQueries({ queryKey: ['session'] }),
    ])
  }

  function forget() {
    applied.clear()
    changedAt.clear()
    resetAt = ++now
  }

  return {
    hinted: (hints) => apply(hints.filter(({ type, id, version }) => version > (applied.get(nameOf(type, id)) ?? 0))),
    // Also when its echo came first: the dialog waits for this refetch, so that it does not close over old data.
    executed: apply,
    reset: async (clear) => {
      forget()
      await startOver(client, { clear })
      for (const query of client.getQueryCache().findAll({ type: 'inactive' })) becameStale(query)
    },
    started: async () => {
      forget()
      await refetchData(client)
    },
    connected: (value) => {
      if (connected && !value) lostAt = Date.now()
      connected = value
    },
    isFollowing,
    staleTime: ({ queryKey }) => (!neverFresh.has(queryKey[0]) && isFollowing() ? FRESH_MS : 0),
    mark: () => now,
    changedSince: (mark, type, id) => resetAt > mark || (changedAt.get(nameOf(type, id)) ?? 0) > mark,
    onStale: (listener) => {
      listeners.add(listener)
      return () => listeners.delete(listener)
    },
  }
}
