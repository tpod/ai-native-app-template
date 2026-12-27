import { describe, expect, it } from 'vitest'
import type { ListState } from '@/lib/list-state'
import { toPageInput } from '@/lib/paged-list'
import { toLoadedPage } from './loaded-page'

const filters = [{ id: 'status', label: 'Status', options: [{ value: 'active', label: 'Active' }] }]
const sorts = { openTaskCount: 'open_task_count' }

describe('toLoadedPage', () => {
  const answer = { items: [0, 1], total: '27', counts: { status: { active: '2' } } }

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

  it('a field that the page fixes does not narrow the list, and a search in it does', () => {
    const input = (search: string) => ({ ...toPageInput({ search, filters: {}, page: 1 }, filters, sorts), buildingId: 'b1' })

    expect(toLoadedPage(answer, input(''), ['buildingId']).filtered).toBe(false)
    expect(toLoadedPage(answer, input('a'), ['buildingId']).filtered).toBe(true)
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
