import { describe, expect, it } from 'vitest'
import { createSealer } from './cache-crypto'

const keyOf = (byte: number) => btoa(String.fromCharCode(...new Uint8Array(32).fill(byte)))
const KEY = keyOf(1)
const OTHER_KEY = keyOf(2)

describe('createSealer', () => {
  it('opens what it sealed', async () => {
    const sealer = await createSealer(KEY, 'v1')
    const value = { name: 'ångström', rows: [1, { done: false }], none: null }

    expect(await sealer.open('a', await sealer.seal('a', value))).toEqual(value)
  })

  it('gives the same owner and ids for the same key and format, and others otherwise', async () => {
    const [one, same, otherKey, otherFormat] = await Promise.all([
      createSealer(KEY, 'v1'),
      createSealer(KEY, 'v1'),
      createSealer(OTHER_KEY, 'v1'),
      createSealer(KEY, 'v2'),
    ])

    expect(same.owner).toBe(one.owner)
    expect(await same.idOf('a')).toBe(await one.idOf('a'))
    expect(new Set([one.owner, otherKey.owner, otherFormat.owner]).size).toBe(3)
    expect(new Set([await one.idOf('a'), await otherKey.idOf('a'), await otherFormat.idOf('a')]).size).toBe(3)
  })

  it('does not open with another key, under another id, or after a change', async () => {
    const sealer = await createSealer(KEY, 'v1')
    const other = await createSealer(OTHER_KEY, 'v1')
    const sealed = await sealer.seal('a', 'value')
    const changed = sealed.data.slice(0)
    new Uint8Array(changed)[0] ^= 1

    await expect(other.open('a', sealed)).rejects.toThrow()
    await expect(sealer.open('b', sealed)).rejects.toThrow()
    await expect(sealer.open('a', { ...sealed, data: changed })).rejects.toThrow()
  })

  it('uses a new iv each time', async () => {
    const sealer = await createSealer(KEY, 'v1')

    const [first, second] = [await sealer.seal('a', 'value'), await sealer.seal('a', 'value')]

    expect(first.iv).toHaveLength(12)
    expect(first.iv).not.toEqual(second.iv)
    expect(new Uint8Array(first.data)).not.toEqual(new Uint8Array(second.data))
  })

  it('shows nothing readable', async () => {
    const sealer = await createSealer(KEY, 'v1')
    const id = await sealer.idOf('secret search')

    const { data } = await sealer.seal(id, { found: 'secret result' })

    expect(new TextDecoder().decode(data)).not.toContain('secret')
    expect(id).not.toContain('secret')
  })
})
