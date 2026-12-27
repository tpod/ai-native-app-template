import { describe, expect, it } from 'vitest'
import {
  countOptions,
  filterRows,
  isFiltered,
  nextSort,
  readListState,
  writeListState,
  type ListConfig,
  type ListState,
} from './list-state'

type Person = { name: string; status: string; roles: string[] }

const people: Person[] = [
  { name: 'Alice Archer', status: 'active', roles: ['admin'] },
  { name: 'Bob', status: 'active', roles: ['member'] },
  { name: 'Carol', status: 'archived', roles: [] },
  { name: 'Dave', status: 'archived', roles: ['admin', 'member'] },
]

const config: ListConfig<Person> = {
  searchIn: (p) => [p.name],
  filters: [
    {
      id: 'status',
      label: 'Status',
      options: [
        { value: 'active', label: 'Active' },
        { value: 'archived', label: 'Archived' },
      ],
      valuesOf: (p) => [p.status],
    },
    {
      id: 'role',
      label: 'Role',
      options: [
        { value: 'admin', label: 'Admin' },
        { value: 'member', label: 'Member' },
        { value: 'none', label: 'No role' },
      ],
      valuesOf: (p) => (p.roles.length > 0 ? p.roles : ['none']),
    },
  ],
  sortable: ['name', 'status'],
}
const paged = { ...config, paged: true }

const all: ListState = { search: '', filters: {}, page: 1 }
const read = (query: string) => readListState(new URLSearchParams(query), config)
const write = (query: string, state: ListState) => writeListState(new URLSearchParams(query), state, config).toString()
const names = (state: Partial<ListState>) => filterRows(people, { ...all, ...state }, config).map((p) => p.name)

describe('readListState', () => {
  it('reads search, filters and sort from the address', () => {
    expect(read('search=portal&status=active,archived&sort=-name')).toEqual({
      search: 'portal',
      filters: { status: ['active', 'archived'] },
      sort: { id: 'name', desc: true },
      page: 1,
    })
  })

  it('ignores what it does not know', () => {
    expect(read('status=bogus,active&role=&sort=nothing&columns=x')).toEqual({
      search: '',
      filters: { status: ['active'] },
      sort: undefined,
      page: 1,
    })
  })

  it('reads the page of a paged list only', () => {
    expect(readListState(new URLSearchParams('page=3'), paged).page).toBe(3)
    expect(read('page=3').page).toBe(1)
  })

  it.each(['0', '-1', 'abc', '1.5', '99999999', ''])('reads page=%s as the first page', (page) => {
    expect(readListState(new URLSearchParams({ page }), paged).page).toBe(1)
  })

  it('cuts what the server would refuse from the search of a paged list', () => {
    expect(readListState(new URLSearchParams({ search: 'x'.repeat(300) }), paged).search).toHaveLength(200)
    expect(readListState(new URLSearchParams({ search: 'a\0b' }), paged).search).toBe('ab')
  })

  it.each([
    ['keeps the spaces around a search that fits', ' '.repeat(200) + 'Alice ', ' '.repeat(200) + 'Alice '],
    ['cuts the spaces before a search that is too long', '  ' + 'x'.repeat(300), 'x'.repeat(200)],
    ['never cuts an emoji in half', 'x'.repeat(199) + '😀', 'x'.repeat(199)],
  ])('%s', (_, search, read) => {
    expect(readListState(new URLSearchParams({ search }), paged).search).toBe(read)
  })
})

describe('writeListState', () => {
  it('leaves defaults out and other parameters alone', () => {
    expect(write('tab=2&status=active&sort=name', { ...all, filters: { status: [] } })).toBe('tab=2')
  })

  it('writes the options in their own order', () => {
    expect(write('', { ...all, search: 'x', filters: { status: ['archived', 'active'] }, sort: { id: 'name', desc: true } })).toBe(
      'search=x&status=active%2Carchived&sort=-name',
    )
  })

  it('keeps two lists of one page apart by their prefix', () => {
    const second = { ...paged, prefix: 'repairs.' }
    const state: ListState = { search: 'mould', filters: { status: ['active'] }, sort: { id: 'name', desc: true }, page: 2 }
    const address = writeListState(new URLSearchParams('search=tom'), state, second)

    expect(address.toString()).toBe('search=tom&repairs.search=mould&repairs.status=active&repairs.sort=-name&repairs.page=2')
    expect(readListState(address, second)).toEqual(state)
    expect(readListState(address, paged)).toEqual({ ...all, search: 'tom' })
  })

  it('writes the page of a paged list, and leaves out the first', () => {
    expect(writeListState(new URLSearchParams(), { ...all, page: 3 }, paged).toString()).toBe('page=3')
    expect(writeListState(new URLSearchParams('page=3'), all, paged).toString()).toBe('')
  })

  it('leaves a parameter named page alone when the list is not paged', () => {
    expect(write('page=3', all)).toBe('page=3')
  })

  it('keeps a space while someone is typing', () => {
    expect(readListState(writeListState(new URLSearchParams(), { ...all, search: 'a ' }, config), config).search).toBe('a ')
  })
})

describe('filterRows', () => {
  it('combines options with or, and filters with and', () => {
    expect(names({ filters: { status: ['active', 'archived'], role: ['admin'] } })).toEqual(['Alice Archer', 'Dave'])
  })

  it('searches every named field, ignoring case and spaces around the text', () => {
    expect(names({ search: '  ARCH ' })).toEqual(['Alice Archer'])
  })

  it('shows everything without search or filters', () => {
    expect(names({})).toHaveLength(4)
  })
})

describe('countOptions', () => {
  it('counts an option with the search and the other filters, but not its own filter', () => {
    const state: ListState = { ...all, filters: { status: ['active'], role: ['none'] } }
    expect(countOptions(people, state, config, 'role')).toEqual({ admin: 1, member: 1, none: 0 })
    expect(countOptions(people, state, config, 'status')).toEqual({ active: 0, archived: 1 })
  })
})

describe('nextSort', () => {
  it('goes ascending, descending, default', () => {
    expect(nextSort(undefined, 'name')).toEqual({ id: 'name', desc: false })
    expect(nextSort({ id: 'name', desc: false }, 'name')).toEqual({ id: 'name', desc: true })
    expect(nextSort({ id: 'name', desc: true }, 'name')).toBeUndefined()
    expect(nextSort({ id: 'name', desc: true }, 'status')).toEqual({ id: 'status', desc: false })
  })
})

describe('isFiltered', () => {
  it('is true for a search or a chosen option, not for a sort or a page', () => {
    expect(isFiltered({ ...all, filters: { status: [] }, sort: { id: 'name', desc: false }, page: 2 })).toBe(false)
    expect(isFiltered({ ...all, search: ' ' })).toBe(false)
    expect(isFiltered({ ...all, search: 'a' })).toBe(true)
    expect(isFiltered({ ...all, filters: { status: ['active'] } })).toBe(true)
  })
})
