import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { latestChangesOf } from '@/api/queries'
import { changedBy } from '@/lib/changed-by'
import { useSession } from '@/lib/session-context'

/** `type` is the aggregate type; without it, rows can belong to a record of any type. For rows inside a record, `idKey` is the key in a change's payload with the row's id. */
export type ChangesOf = { type?: string; idKey?: string }

/**
 * Who changed the highlighted rows, for users who may read history. The change stream carries no names, so they are
 * read once a row is highlighted. Until they are, and when that fails, there is no name: what was read before the change
 * could name someone else.
 */
export function useMarkedBy(marked: ReadonlySet<string>, changesOf?: ChangesOf): ReadonlyMap<string, string> {
  const { id: userId, permissions } = useSession().user
  const enabled = !!changesOf && marked.size > 0 && permissions.includes('history.read')
  const latest = useQuery({ ...latestChangesOf(changesOf?.type), enabled, staleTime: 0 })
  const data = latest.isFetching || latest.isError ? undefined : latest.data
  const { dataUpdatedAt } = latest
  const idKey = changesOf?.idKey
  return useMemo(
    () => changedBy([...marked], data ?? [], { userId, now: dataUpdatedAt, idKey }),
    [marked, data, dataUpdatedAt, userId, idKey],
  )
}
