import { describe, expect, it, vi } from 'vitest'
import { STORE_BYTES, STORE_ENTRIES, STORE_ENTRY_BYTES, STORE_MS, STORE_TIDY_AFTER } from './cache-config'
import { createSealer } from './cache-crypto'
import type { EntryDb, EntryInfo } from './entry-db'
import { createMemoryEntryDb } from './memory-entry-db'
import { createPageStore, tidy, type StoredPage } from './page-store'

const keyOf = (byte: number) => btoa(String.fromCharCode(...new Uint8Array(32).fill(byte)))
const storeOf = async (db: EntryDb, { key = 1, format = 'v1', now = 100 } = {}) =>
  createPageStore(db, await createSealer(keyOf(key), format), () => now)

const page = (data: unknown, updatedAt = 1): StoredPage => ({ queryKey: ['Note', 'list', 'x'], data, updatedAt })
const record = (id: string): StoredPage => ({ queryKey: ['Note', 'item', id, 'get_note'], data: id, updatedAt: 1 })
const list = (id: string): StoredPage => ({ queryKey: ['Note', 'list', 'list_notes', id], data: id, updatedAt: 1 })

const sealed = { iv: new Uint8Array(12), data: new ArrayBuffer(1) }
const info = (id: string, change: Partial<EntryInfo> = {}): EntryInfo => ({ id, owner: 'a', viewedAt: 0, updatedAt: 1, size: 1, ...change })
const idsIn = async (db: EntryDb) => (await db.infos()).map(({ id }) => id)

describe('a page store', () => {
  it('reads what it saved', async () => {
    const store = await storeOf(createMemoryEntryDb())

    await store.save('a', page({ name: 'x' }, 5), 9)

    expect(await store.read('a')).toEqual(page({ name: 'x' }, 5))
    expect(await store.read('b')).toBeUndefined()
  })

  it('finds nothing with another key or format, and clears only its own', async () => {
    const db = createMemoryEntryDb()
    const store = await storeOf(db)
    const otherUser = await storeOf(db, { key: 2 })
    await store.save('a', page('mine'), 1)
    await otherUser.save('b', page('theirs'), 1)

    expect(await otherUser.read('a')).toBeUndefined()
    expect(await (await storeOf(db, { format: 'v2' })).read('a')).toBeUndefined()

    await store.clear()
    expect(await store.read('a')).toBeUndefined()
    expect((await otherUser.read('b'))?.data).toBe('theirs')
  })

  it('keeps the newer of two', async () => {
    const store = await storeOf(createMemoryEntryDb())

    await store.save('a', page('new', 2), 1)
    await store.save('a', page('old', 1), 1)

    expect((await store.read('a'))?.data).toBe('new')
  })

  it('counts a view of older data, which another tab still shows', async () => {
    const db = createMemoryEntryDb()
    const store = await storeOf(db)
    await store.save('a', page('new', 2), 1)

    await store.save('a', page('old', 1), 7)

    expect(await db.infos()).toMatchObject([{ viewedAt: 7, updatedAt: 2 }])
  })

  it('stays within the limits while it saves', async () => {
    const db = createMemoryEntryDb()
    for (let i = 0; i < STORE_ENTRIES; i++) await db.put(info(`${i}`), sealed)
    const store = await storeOf(db)

    for (let i = 0; i < STORE_TIDY_AFTER; i++) await store.save(`new ${i}`, page('data'), 9)

    expect(await db.infos()).toHaveLength(STORE_ENTRIES)
    expect((await store.read('new 0'))?.data).toBe('data')
  })

  it('counts a later view without changing the data, and adds nothing for an unknown page', async () => {
    const db = createMemoryEntryDb()
    const store = await storeOf(db)
    await store.save('a', page('data'), 1)

    await store.touch('a', 7)
    await store.touch('unknown', 7)

    expect(await db.infos()).toMatchObject([{ viewedAt: 7, updatedAt: 1 }])
    expect((await store.read('a'))?.data).toBe('data')
  })

  it('forgets a page', async () => {
    const db = createMemoryEntryDb()
    const store = await storeOf(db)
    await store.save('a', page('data'), 1)

    await store.forget('a')

    expect(await db.infos()).toEqual([])
  })

  it('does not store a page that is too large, nor keep the older one', async () => {
    const db = createMemoryEntryDb()
    const store = await storeOf(db)
    await store.save('a', page('small', 1), 1)

    await store.save('a', page('x'.repeat(STORE_ENTRY_BYTES), 2), 1)

    expect(await db.infos()).toEqual([])
  })

  it('keeps a newer page when an older one is too large', async () => {
    const store = await storeOf(createMemoryEntryDb())
    await store.save('a', page('small', 2), 1)

    await store.save('a', page('x'.repeat(STORE_ENTRY_BYTES), 1), 1)

    expect((await store.read('a'))?.data).toBe('small')
  })

  it('deletes an entry that cannot be opened', async () => {
    const db = createMemoryEntryDb()
    const store = await storeOf(db)
    await store.save('a', page('data'), 1)
    const [{ id }] = await db.infos()
    new Uint8Array((await db.get(id))!.data)[0] ^= 1

    expect(await store.read('a')).toBeUndefined()
    expect(await db.infos()).toEqual([])
  })

  it('finds a page until nobody viewed it for 7 days, and then deletes it', async () => {
    const db = createMemoryEntryDb()
    await (await storeOf(db)).save('a', page('data'), 1)
    const onTime = await storeOf(db, { now: STORE_MS + 1 })
    const tooLate = await storeOf(db, { now: STORE_MS + 2 })

    expect((await onTime.read('a'))?.data).toBe('data')
    expect(await onTime.recent({ records: 1, lists: 1 })).toHaveLength(1)
    expect(await tooLate.recent({ records: 1, lists: 1 })).toEqual([])
    expect(await tooLate.read('a')).toBeUndefined()
    expect(await db.infos()).toEqual([])
  })

  it('finds nothing when the database fails', async () => {
    const fails = async () => {
      throw new Error('closed')
    }
    const store = await storeOf({ get: fails, infos: fails, put: fails, touch: fails, remove: fails })

    expect(await store.read('a')).toBeUndefined()
    expect(await store.recent({ records: 1, lists: 1 })).toEqual([])
    await store.save('a', page('data'), 1)
    await store.touch('a', 1)
    await store.forget('a')
    await store.clear()
  })

  describe('recent', () => {
    it('gives the pages viewed last, newest first, up to a number of records and of lists', async () => {
      const db = createMemoryEntryDb()
      const store = await storeOf(db)
      await (await storeOf(db, { key: 2 })).save('other', record('other'), 99)
      for (let i = 0; i < 40; i++) await store.save(`${i}`, i % 4 === 0 ? list(`${i}`) : record(`${i}`), i)

      const found = (await store.recent({ records: 20, lists: 5 })).map(({ queryKey, data }) => ({ kind: queryKey[1], id: Number(data) }))

      const idsOf = (kind: string) => found.filter((page) => page.kind === kind).map(({ id }) => id)
      expect(idsOf('item')).toEqual(Array.from({ length: 40 }, (_, i) => 39 - i).filter((i) => i % 4 !== 0).slice(0, 20))
      expect(idsOf('list')).toEqual([36, 32, 28, 24, 20])
      expect(found.map(({ id }) => id)).toEqual(found.map(({ id }) => id).toSorted((a, b) => b - a))
    })

    it('opens at most 60 entries', async () => {
      const db = createMemoryEntryDb()
      const store = await storeOf(db)
      for (let i = 0; i < 70; i++) await store.save(`${i}`, record(`${i}`), i)
      const get = vi.spyOn(db, 'get')

      await store.recent({ records: 20, lists: 5 })

      expect(get).toHaveBeenCalledTimes(60)
    })
  })

  describe('on a full disk', () => {
    const full = () => Promise.reject(new DOMException('full', 'QuotaExceededError'))

    it('makes room and tries once more', async () => {
      const db = createMemoryEntryDb()
      for (let i = 0; i < 8; i++) await db.put(info(`${i}`, { viewedAt: i }), sealed)
      const store = await storeOf(db)
      vi.spyOn(db, 'put').mockImplementationOnce(full)

      await store.save('a', page('data'), 9)

      expect((await store.read('a'))?.data).toBe('data')
      expect((await idsIn(db)).slice(0, 6)).toEqual(['2', '3', '4', '5', '6', '7'])
    })

    it('stops saving when that does not help', async () => {
      const db = createMemoryEntryDb()
      const store = await storeOf(db)
      const put = vi.spyOn(db, 'put').mockImplementation(full)

      await store.save('a', page('data'), 1)
      await store.save('b', page('data'), 1)

      expect(put).toHaveBeenCalledTimes(2)
    })
  })
})

describe('tidy', () => {
  const now = STORE_MS * 2

  it('drops what nobody viewed for 7 days, whoever it belongs to', async () => {
    const db = createMemoryEntryDb()
    await db.put(info('kept', { viewedAt: now - STORE_MS }), sealed)
    await db.put(info('old', { viewedAt: now - STORE_MS - 1 }), sealed)
    await db.put(info('old of another', { viewedAt: now - STORE_MS - 1, owner: 'b' }), sealed)

    await tidy(db, now)

    expect(await idsIn(db)).toEqual(['kept'])
  })

  it('keeps the pages viewed last when there are too many', async () => {
    const db = createMemoryEntryDb()
    for (let i = 0; i < STORE_ENTRIES + 3; i++) await db.put(info(`${i}`, { viewedAt: now + i, owner: i % 2 ? 'a' : 'b' }), sealed)

    await tidy(db, now)

    const ids = await idsIn(db)
    expect(ids).toHaveLength(STORE_ENTRIES)
    expect(ids[0]).toBe('3')
  })

  it('drops the oldest until the rest fits', async () => {
    const db = createMemoryEntryDb()
    const size = STORE_BYTES / 4
    for (let i = 0; i < 6; i++) await db.put(info(`${i}`, { viewedAt: now + i, owner: i % 2 ? 'a' : 'b', size }), sealed)

    await tidy(db, now)

    expect(await idsIn(db)).toEqual(['2', '3', '4', '5'])
  })
})
