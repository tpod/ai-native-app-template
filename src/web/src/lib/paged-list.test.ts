import { describe, expect, it } from 'vitest'
import { lastPage, rangeText, toPageInput } from './paged-list'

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
