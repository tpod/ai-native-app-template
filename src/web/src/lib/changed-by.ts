import type { QueryResult } from '@/api/actions'
import { actorText } from '@/lib/labels'

type Entry = QueryResult<'list_activity'>[number]

/** A row can also change through another record that it shows. Its own newest change is then older than this. */
const RECENT_MS = 10 * 60_000

type Options = {
  /** The user looking at the page. */
  userId: string
  now: number
  /** For rows inside a record: the key in the change's payload that holds the row's id. */
  idKey?: string
}

/** Who changed each of these rows last, by the row's id. What the user did themselves on the web needs no name. */
export function changedBy(rowIds: string[], newestFirst: Entry[], { userId, now, idKey }: Options): Map<string, string> {
  const names = new Map<string, string>()
  for (const id of rowIds) {
    const found = newestFirst.find(({ aggregateId, change }) =>
      idKey ? (change.payload as Record<string, unknown> | null)?.[idKey] === id : aggregateId === id,
    )?.change
    if (!found || now - Date.parse(found.occurredAt) > RECENT_MS) continue
    const name = nameOf(found, userId)
    if (name) names.set(id, name)
  }
  return names
}

function nameOf({ channel, userId, userName, agentName }: Entry['change'], ownId: string) {
  if (channel === 'in_process') return 'The system'
  if (agentName) return userId === ownId ? agentName : actorText(userName, agentName)
  if (channel === 'mcp') return userId === ownId ? 'Your agent' : userName ? `${userName}'s agent` : 'An agent'
  return userId === ownId ? undefined : userName
}
