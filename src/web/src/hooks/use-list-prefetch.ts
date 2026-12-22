import { useEffect, useEffectEvent, useMemo, useState } from 'react'
import type { BatchRecordDefinition, RecordDefinition } from '@/api/queries'
import { useCache } from '@/lib/cache-context'
import type { AnyQuery } from '@/lib/prefetch'
import { rowsToPrefetch, type Rows } from '@/lib/prefetch-plan'
import { createRowIntent, type RowIntent } from '@/lib/row-intent'

/* eslint-disable @typescript-eslint/no-explicit-any -- a list does not care what its records hold */

/**
 * The record that a row of the list opens. It is loaded when the user points at the row, and for every row of a short
 * list. `rows` loads more of them ahead, which takes a record that can be read together with others.
 */
export type ListPrefetch<R extends Rows = Rows> =
  | { detail: RecordDefinition<any>; rows?: 'none' }
  | { detail: BatchRecordDefinition<any>; rows: R }

type ShownList = {
  /** Ids of the rows on screen. Keep the reference stable while the rows are the same. */
  ids: string[]
  /** All rows of the list, also on other pages. */
  total: number
  /** Whether a search or a filter narrowed it. */
  filtered: boolean
  /** The rows answer an earlier question than the one asked now. */
  stale: boolean
  /** When the rows were read. Their records may have changed too, so they are looked at again. */
  updatedAt: number
  prefetch?: ListPrefetch
  /** The query of the page after this one. */
  next?: AnyQuery
}

/** Loads what the user is likely to open next from a list. Returns what its rows have to report, if anything. */
export function useListPrefetch({ ids, total, filtered, stale, updatedAt, prefetch, next }: ShownList): RowIntent | undefined {
  const { prefetcher } = useCache()
  const [scope] = useState(() => ({}))
  const detail = prefetch?.detail

  const load = useEffectEvent(() => {
    if (prefetch) prefetcher.details(scope, prefetch.detail, rowsToPrefetch({ ids, total, filtered, rows: prefetch.rows ?? 'none' }))
    if (next) prefetcher.later(scope, [next])
  })
  useEffect(() => {
    // The user has moved on from these rows, so what still waits for them is not worth loading.
    if (stale) prefetcher.leave(scope)
    else load()
  }, [prefetcher, scope, stale, ids, total, filtered, updatedAt])
  useEffect(() => () => prefetcher.leave(scope), [prefetcher, scope])

  const intent = useMemo(() => detail && createRowIntent((id) => prefetcher.now(detail.query(id))), [detail, prefetcher])
  useEffect(() => () => intent?.leave(), [intent])
  return intent
}
