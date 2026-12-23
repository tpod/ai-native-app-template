import type { Sealed } from '@/lib/cache-crypto'

/** Where the browser keeps encrypted entries. Knows nothing about users, keys or queries. */

export type EntryInfo = {
  id: string
  /** Whose it is, see `Sealer`. */
  owner: string
  viewedAt: number
  /** When the server gave the data. */
  updatedAt: number
  /** Bytes of encrypted data. */
  size: number
}

export type EntryDb = {
  get(id: string): Promise<(Sealed & Pick<EntryInfo, 'viewedAt'>) | undefined>
  /** Everything known about the entries, without their data. */
  infos(): Promise<EntryInfo[]>
  /** In one transaction: keeps the data with the later `updatedAt`, and the later `viewedAt`. */
  put(info: EntryInfo, sealed: Sealed): Promise<void>
  /** Does nothing when there is no such entry. */
  touch(id: string, viewedAt: number): Promise<void>
  remove(ids: string[]): Promise<void>
}

const NAME = 'app-cache'
const VERSION = 1
/** Two stores, so that reading what there is does not read the data. */
const ENTRIES = 'entries'
const INFO = 'info'

/** Null when this browser has none, or refuses to open it. */
export async function openEntryDb(): Promise<EntryDb | null> {
  // Without a secure context there is no encryption, and nothing is ever stored in plain text.
  if (typeof indexedDB === 'undefined' || !globalThis.crypto?.subtle) return null
  try {
    return entryDb(await open())
  } catch {
    return null
  }
}

function open() {
  return new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open(NAME, VERSION)
    let gaveUp = false
    request.onupgradeneeded = () => {
      request.result.createObjectStore(ENTRIES, { keyPath: 'id' })
      request.result.createObjectStore(INFO, { keyPath: 'id' })
    }
    request.onsuccess = () => {
      const db = request.result
      // Another tab has a newer version of the app, and cannot open the database while this one does.
      db.onversionchange = () => db.close()
      if (gaveUp) db.close()
      else resolve(db)
    }
    request.onerror = () => reject(request.error)
    request.onblocked = () => {
      gaveUp = true
      reject(new Error('Another tab keeps an older version of the database open.'))
    }
  })
}

function entryDb(db: IDBDatabase): EntryDb {
  /** Resolves with the result of the request once everything is written. */
  const run = <T>(stores: string[], mode: IDBTransactionMode, work: (transaction: IDBTransaction) => IDBRequest<T> | void) =>
    new Promise<T | undefined>((resolve, reject) => {
      const transaction = db.transaction(stores, mode)
      const request = work(transaction)
      transaction.oncomplete = () => resolve(request?.result)
      // A full disk shows up here only, and not at the request.
      transaction.onabort = () => reject(transaction.error)
    })

  return {
    get: async (id) => {
      let info: IDBRequest<EntryInfo | undefined> | undefined
      const entry = await run<(Sealed & { id: string }) | undefined>([ENTRIES, INFO], 'readonly', (transaction) => {
        info = transaction.objectStore(INFO).get(id)
        return transaction.objectStore(ENTRIES).get(id)
      })
      return entry && { iv: entry.iv, data: entry.data, viewedAt: info?.result?.viewedAt ?? 0 }
    },
    infos: async () => (await run<EntryInfo[]>([INFO], 'readonly', (transaction) => transaction.objectStore(INFO).getAll())) ?? [],
    put: async (info, sealed) => {
      await run([ENTRIES, INFO], 'readwrite', (transaction) => {
        const infos = transaction.objectStore(INFO)
        const read: IDBRequest<EntryInfo | undefined> = infos.get(info.id)
        read.onsuccess = () => {
          const old = read.result
          const viewedAt = Math.max(info.viewedAt, old?.viewedAt ?? 0)
          if (old && old.updatedAt > info.updatedAt) return void infos.put({ ...old, viewedAt })
          infos.put({ ...info, viewedAt })
          transaction.objectStore(ENTRIES).put({ id: info.id, ...sealed })
        }
      })
    },
    touch: async (id, viewedAt) => {
      await run([INFO], 'readwrite', (transaction) => {
        const infos = transaction.objectStore(INFO)
        const read: IDBRequest<EntryInfo | undefined> = infos.get(id)
        read.onsuccess = () => {
          const old = read.result
          if (old) infos.put({ ...old, viewedAt: Math.max(viewedAt, old.viewedAt) })
        }
      })
    },
    remove: async (ids) => {
      await run([ENTRIES, INFO], 'readwrite', (transaction) => {
        for (const id of ids) {
          transaction.objectStore(ENTRIES).delete(id)
          transaction.objectStore(INFO).delete(id)
        }
      })
    },
  }
}
