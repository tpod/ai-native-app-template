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

const read = (query: string) => readListState(new URLSearchParams(query), config)
const write = (query: string, state: ListState) => writeListState(new URLSearchParams(query), state, config).toString()
const names = (state: Partial<ListState>) =>
  filterRows(people, { search: '', filters: {}, ...state }, config).map((p) => p.name)

describe('readListState', () => {
  it('reads search, filters and sort from the address', () => {
    expect(read('search=portal&status=active,archived&sort=-name')).toEqual({
      search: 'portal',
      filters: { status: ['active', 'archived'] },
      sort: { id: 'name', desc: true },
    })
  })

  it('ignores what it does not know', () => {
    expect(read('status=bogus,active&role=&sort=nothing&columns=x')).toEqual({
      search: '',
      filters: { status: ['active'] },
      sort: undefined,
    })
  })
})

describe('writeListState', () => {
  it('leaves defaults out and other parameters alone', () => {
    expect(write('tab=2&status=active&sort=name', { search: '', filters: { status: [] } })).toBe('tab=2')
  })

  it('writes the options in their own order', () => {
    expect(write('', { search: 'x', filters: { status: ['archived', 'active'] }, sort: { id: 'name', desc: true } })).toBe(
      'search=x&status=active%2Carchived&sort=-name',
    )
  })

  it('keeps a space while someone is typing', () => {
    expect(readListState(writeListState(new URLSearchParams(), { search: 'a ', filters: {} }, config), config).search).toBe('a ')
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
    const state: ListState = { search: '', filters: { status: ['active'], role: ['none'] } }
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
  it('is true for a search or a chosen option, not for a sort', () => {
    expect(isFiltered({ search: '', filters: { status: [] }, sort: { id: 'name', desc: false } })).toBe(false)
    expect(isFiltered({ search: ' ', filters: {} })).toBe(false)
    expect(isFiltered({ search: 'a', filters: {} })).toBe(true)
    expect(isFiltered({ search: '', filters: { status: ['active'] } })).toBe(true)
  })
})
