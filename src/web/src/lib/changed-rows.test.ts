import { describe, expect, it } from 'vitest'
import { changedRows, type Answer } from './changed-rows'

type Row = { id: string; name: string }

const row = (id: string, name = id): Row => ({ id, name })
const list = (...rows: Row[]): Answer<Row> => ({ question: 'q', rows })
const pageOf = (page: number, total: number, ...rows: Row[]): Answer<Row> => ({ question: 'q', rows, paging: { page, total } })

describe('changedRows', () => {
  it.each<[string, Answer<Row>, Answer<Row>, string[]]>([
    ['marks a row whose content changed', list(row('a'), row('b')), list(row('a'), row('b', 'x')), ['b']],
    ['marks only the row that was inserted', list(row('a'), row('b')), list(row('new'), row('a'), row('b')), ['new']],
    ['marks nothing for the same content in new objects', list(row('a'), row('b')), list(row('a'), row('b')), []],
    ['marks nothing when a row is removed', list(row('a'), row('b')), list(row('b')), []],
    ['marks nothing when only the order changed', list(row('a'), row('b')), list(row('b'), row('a')), []],
    ['marks nothing for another question', { question: 'q1', rows: [row('a')] }, { question: 'q2', rows: [row('b')] }, []],
    ['marks the first row of a list that was empty', list(), list(row('a')), ['a']],
    ['skips a row pulled in from the next page', pageOf(1, 3, row('a'), row('b')), pageOf(1, 2, row('b'), row('c')), []],
    ['marks a row added at the end of a page', pageOf(1, 1, row('a')), pageOf(1, 2, row('a'), row('b')), ['b']],
    ['skips a row pushed in from the page before', pageOf(2, 4, row('c'), row('d')), pageOf(2, 5, row('b'), row('c')), []],
    ['marks a changed row on any page', pageOf(2, 3, row('c')), pageOf(2, 3, row('c', 'x')), ['c']],
  ])('%s', (_, before, after, marked) => {
    expect(changedRows(before, after)).toEqual(marked)
  })
})
