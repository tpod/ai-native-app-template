import { describe, expect, it } from 'vitest'
import { nextPage, rowsToPrefetch, type Rows } from './prefetch-plan'

const ids = (n: number) => Array.from({ length: n }, (_, i) => `${i}`)

describe('rowsToPrefetch', () => {
  it.each<Rows>(['none', 'filtered', 'page', 2])('is every row of a list of five, also with %s', (rows) => {
    expect(rowsToPrefetch({ ids: ids(5), total: 5, filtered: false, rows })).toEqual(ids(5))
  })

  it.each<[Rows, boolean, number]>([
    ['none', true, 0],
    ['filtered', false, 0],
    ['filtered', true, 6],
    ['page', false, 6],
    [2, false, 2],
  ])('of a list of six with %s, filtered: %s, is %i rows', (rows, filtered, count) => {
    expect(rowsToPrefetch({ ids: ids(6), total: 6, filtered, rows })).toEqual(ids(count))
  })

  it('is what the page shows, not the total', () => {
    expect(rowsToPrefetch({ ids: [], total: 5, filtered: false, rows: 'page' })).toEqual([])
    // The last page of a long list.
    expect(rowsToPrefetch({ ids: ids(1), total: 26, filtered: false, rows: 'none' })).toEqual([])
  })
})

describe('nextPage', () => {
  it.each([
    [1, 26, 2],
    [1, 25, undefined],
    [2, 26, undefined],
    [9, 26, undefined],
    [1, 0, undefined],
  ])('after page %i of %i rows is %s', (page, total, next) => {
    expect(nextPage(page, total)).toBe(next)
  })
})
