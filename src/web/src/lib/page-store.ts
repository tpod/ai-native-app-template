import type { QueryKey } from '@tanstack/react-query'
import { STORE_BYTES, STORE_ENTRIES, STORE_ENTRY_BYTES, STORE_LOOKED_AT, STORE_MS, STORE_TIDY_AFTER } from '@/lib/cache-config'
import type { Sealed, Sealer } from '@/lib/cache-crypto'
import type { EntryDb, EntryInfo } from '@/lib/entry-db'

/** The answer to one query, as it is stored. */
export type StoredPage = {
  queryKey: QueryKey
  data: unknown
  /** When the server gave the data. */
  updatedAt: number
}

/**
 * The stored pages of one user, each under the hash of its query. The app works without them, so nothing here rejects:
 * when the browser fails, a page is not found or not saved.
 */
export type PageStore = {
  /** The same for one user, access and data format. */
  owner: string
  read(hash: string): Promise<StoredPage | undefined>
  /** Saves the data, unless newer data is there. */
  save(hash: string, page: StoredPage, viewedAt: number): Promise<void>
  touch(hash: string, viewedAt: number): Promise<void>
  forget(hash: string): Promise<void>
  /** The pages viewed last, newest first. */
  recent(most: { records: number; lists: number }): Promise<StoredPage[]>
  /** Deletes all entries of this owner. */
  clear(): Promise<void>
}

export function createPageStore(db: EntryDb, sealer: Sealer, now = () => Date.now()): PageStore {
  const { owner } = sealer
  let isFull = false
  let saves = 0

  async function readEntry(id: string): Promise<StoredPage | undefined> {
    const entry = await db.get(id)
    if (!entry) return undefined
    try {
      if (!isTooOld(entry, now())) return (await sealer.open(id, entry)) as StoredPage
    } catch {
      // It was changed, or is not ours. It goes, like one that is too old.
    }
    await db.remove([id])
    return undefined
  }

  async function write(info: EntryInfo, sealed: Sealed) {
    try {
      await db.put(info, sealed)
    } catch (error) {
      if (!isQuotaExceeded(error)) throw error
      try {
        await makeRoom(db)
        await db.put(info, sealed)
      } catch {
        // Trying again with every page would only cost time.
        isFull = true
      }
    }
  }

  return {
    owner,
    read: (hash) => orElse(undefined, async () => readEntry(await sealer.idOf(hash))),
    save: (hash, page, viewedAt) =>
      orElse(undefined, async () => {
        if (isFull) return
        const id = await sealer.idOf(hash)
        const sealed = await sealer.seal(id, page)
        const size = sealed.data.byteLength
        if (size > STORE_ENTRY_BYTES) {
          // Older data would otherwise stay, and show again next time.
          const old = (await db.infos()).find((info) => info.id === id)
          if (old && old.updatedAt <= page.updatedAt) await db.remove([id])
          return
        }
        await write({ id, owner, viewedAt, updatedAt: page.updatedAt, size }, sealed)
        if (++saves % STORE_TIDY_AFTER === 0) await tidy(db, now())
      }),
    touch: (hash, viewedAt) => orElse(undefined, async () => db.touch(await sealer.idOf(hash), viewedAt)),
    forget: (hash) => orElse(undefined, async () => db.remove([await sealer.idOf(hash)])),
    recent: (most) =>
      orElse([], async () => {
        const left = { ...most }
        const found: StoredPage[] = []
        const newest = newestFirst((await db.infos()).filter((info) => info.owner === owner))
        for (const { id } of newest.slice(0, STORE_LOOKED_AT)) {
          if (left.records + left.lists === 0) break
          const page = await readEntry(id)
          if (!page) continue
          const kind = page.queryKey[1] === 'item' ? 'records' : 'lists'
          if (left[kind] === 0) continue
          left[kind]--
          found.push(page)
        }
        return found
      }),
    clear: () =>
      orElse(undefined, async () => {
        const infos = await db.infos()
        await db.remove(infos.filter((info) => info.owner === owner).map(({ id }) => id))
      }),
  }
}

/** Deletes what is too old or too much, of every owner. Needs no key. */
export function tidy(db: EntryDb, now: number): Promise<void> {
  return orElse(undefined, async () => {
    let bytes = 0
    let isOver = false
    const dropped = newestFirst(await db.infos()).filter((info, i) => {
      bytes += info.size
      isOver ||= i >= STORE_ENTRIES || bytes > STORE_BYTES || isTooOld(info, now)
      return isOver
    })
    if (dropped.length > 0) await db.remove(dropped.map(({ id }) => id))
  })
}

/** Deletes the quarter that was viewed longest ago, of every owner. */
async function makeRoom(db: EntryDb) {
  const infos = newestFirst(await db.infos())
  await db.remove(infos.slice(Math.floor(infos.length * 0.75)).map(({ id }) => id))
}

const isTooOld = ({ viewedAt }: Pick<EntryInfo, 'viewedAt'>, now: number) => viewedAt < now - STORE_MS

const newestFirst = (infos: EntryInfo[]) => infos.toSorted((a, b) => b.viewedAt - a.viewedAt)

const isQuotaExceeded = (error: unknown) => error instanceof Error && error.name === 'QuotaExceededError'

async function orElse<T>(fallback: T, work: () => Promise<T>): Promise<T> {
  try {
    return await work()
  } catch {
    return fallback
  }
}
