import type { Sealed } from './cache-crypto'
import type { EntryDb, EntryInfo } from './entry-db'

/** An `EntryDb` for tests, which run without IndexedDB. */
export function createMemoryEntryDb(): EntryDb {
  const entries = new Map<string, { info: EntryInfo; sealed: Sealed }>()
  return {
    get: async (id) => {
      const entry = entries.get(id)
      return entry && { ...entry.sealed, viewedAt: entry.info.viewedAt }
    },
    infos: async () => [...entries.values()].map(({ info }) => info),
    put: async (info, sealed) => {
      const old = entries.get(info.id)
      const newer = old && old.info.updatedAt > info.updatedAt ? old : { info, sealed }
      entries.set(info.id, { ...newer, info: { ...newer.info, viewedAt: Math.max(info.viewedAt, old?.info.viewedAt ?? 0) } })
    },
    touch: async (id, viewedAt) => {
      const entry = entries.get(id)
      if (entry) entry.info = { ...entry.info, viewedAt: Math.max(viewedAt, entry.info.viewedAt) }
    },
    remove: async (ids) => ids.forEach((id) => entries.delete(id)),
  }
}
