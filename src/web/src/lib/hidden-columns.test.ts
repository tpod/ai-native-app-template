import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { readHidden, writeHidden } from './hidden-columns'

const stored = new Map<string, string>()
const storage = {
  getItem: (key: string) => stored.get(key) ?? null,
  setItem: (key: string, value: string) => void stored.set(key, value),
}

beforeEach(() => {
  stored.clear()
  vi.stubGlobal('localStorage', storage)
})
afterEach(() => vi.unstubAllGlobals())

describe('hidden columns', () => {
  it('remembers them per table', () => {
    writeHidden('users', ['roles'])

    expect(readHidden('users', ['roles', 'created'])).toEqual(['roles'])
    expect(readHidden('webhooks', ['roles'])).toEqual([])
  })

  it('shows every column when what is stored is broken or out of date', () => {
    for (const value of ['{broken', '"text"', '["gone"]', '[1]']) {
      stored.set('columns:users', value)
      expect(readHidden('users', ['roles'])).toEqual([])
    }
  })

  it('works without storage', () => {
    vi.stubGlobal('localStorage', {
      getItem: () => {
        throw new Error('denied')
      },
      setItem: () => {
        throw new Error('denied')
      },
    })

    expect(() => writeHidden('users', ['roles'])).not.toThrow()
    expect(readHidden('users', ['roles'])).toEqual([])
  })
})
