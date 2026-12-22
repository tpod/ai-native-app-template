import { describe, expect, it } from 'vitest'
import type { ListState } from './list-state'
import { lastPage, rangeText, toLoadedPage, toPageInput } from './paged-list'

const filters = [{ id: 'status', label: 'Status', options: [{ value: 'active', label: 'Active' }] }]
const sorts = { openTaskCount: 'open_task_count' }
const rows = (n: number) => Array.from({ length: n }, (_, i) => i)

describe('toPageInput', () => {
  it('asks for a page of 25 with counts, and leaves the rest to the server', () => {
    expect(toPageInput({ search: ' ', filters: {}, page: 1 }, filters, sorts)).toEqual({ page: 1, pageSize: 25, includeCounts: true })
  })

  it('passes the search trimmed, the filters, and the sort under the name the server knows', () => {
    const state = { search: ' por ', filters: { status: ['active'] }, sort: { id: 'openTaskCount', desc: true }, page: 3 }

    expect(toPageInput(state, filters, sorts)).toEqual({
      page: 3,
      pageSize: 25,
      includeCounts: true,
      search: 'por',
      status: ['active'],
      sort: 'open_task_count',
      descending: true,
    })
  })
})

describe('toLoadedPage', () => {
  const answer = { items: rows(2), total: '27', counts: { status: { active: '2' } } }

  it('remembers the page, and turns the numbers of the answer into numbers', () => {
    const input = toPageInput({ search: '', filters: {}, page: 2 }, filters, sorts)

    expect(toLoadedPage(answer, input)).toMatchObject({ items: [0, 1], total: 27, counts: { status: { active: 2 } }, page: 2, filtered: false })
  })

  it.each<Pick<ListState, 'search' | 'filters'>>([
    { search: 'a', filters: {} },
    { search: '', filters: { status: ['active'] } },
  ])('remembers that $search$filters narrowed the list', (state) => {
    expect(toLoadedPage(answer, toPageInput({ ...state, page: 1 }, filters, sorts)).filtered).toBe(true)
  })

  it('a sort or another page does not narrow the list', () => {
    const state = { search: '', filters: {}, sort: { id: 'openTaskCount', desc: true }, page: 2 }

    expect(toLoadedPage(answer, toPageInput(state, filters, sorts)).filtered).toBe(false)
  })

  it('answers the same question only for the same page, search, filters and sort', () => {
    const question = (change: Partial<ListState>) =>
      toLoadedPage(answer, toPageInput({ search: '', filters: {}, page: 1, ...change }, filters, sorts)).question

    expect(question({})).toBe(question({}))
    const others = [
      question({ page: 2 }),
      question({ search: 'a' }),
      question({ filters: { status: ['active'] } }),
      question({ sort: { id: 'openTaskCount', desc: true } }),
    ]
    expect(new Set([question({}), ...others]).size).toBe(5)
  })

  it('has no counts when the server sent none', () => {
    const input = toPageInput({ search: '', filters: {}, page: 1 }, filters, sorts)

    expect(toLoadedPage({ ...answer, counts: null }, input).counts).toEqual({})
  })
})

describe('lastPage', () => {
  it.each([
    [0, 1],
    [1, 1],
    [25, 1],
    [26, 2],
    [120, 5],
  ])('%i rows end on page %i', (total, page) => {
    expect(lastPage(total)).toBe(page)
  })
})

describe('rangeText', () => {
  it('says which rows are shown', () => {
    expect(rangeText({ items: rows(25), total: 120, page: 2 })).toBe('26–50 of 120')
    expect(rangeText({ items: rows(20), total: 120, page: 5 })).toBe('101–120 of 120')
  })

  it('names no range without rows', () => {
    expect(rangeText({ items: [], total: 0, page: 1 })).toBe('0 of 0')
  })
})
