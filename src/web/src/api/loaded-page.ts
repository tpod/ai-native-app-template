import type { PageInput } from '@/lib/paged-list'

/** What the cache holds of one page of a list. It is stored in the browser too, so its shape belongs to the queries. */

/** An answer, with what it was asked for: it stays on screen while the next one loads, when the address already differs. */
export type LoadedPage<T> = {
  items: T[]
  total: number
  counts: Record<string, Record<string, number>>
  page: number
  /** Whether a search or a filter narrowed it. */
  filtered: boolean
  /** Everything it was asked for, as one text: two answers with the same one differ only by what changed meanwhile. */
  question: string
}

/** The generated types allow a string for every number. */
export type PageAnswer<T> = {
  items: T[]
  total: number | string
  counts: null | Record<string, Record<string, number | string>>
}

/** Every other field of the input narrows the list: the search or a filter. */
const notNarrowing = new Set(['page', 'pageSize', 'includeCounts', 'sort', 'descending'])

/** @param within Fields that the page fixes. They do not count as narrowing, because the user cannot clear them. */
export function toLoadedPage<T>(answer: PageAnswer<T>, input: PageInput, within: readonly string[] = []): LoadedPage<T> {
  const numbers = (counts: Record<string, number | string>) =>
    Object.fromEntries(Object.entries(counts).map(([option, count]) => [option, Number(count)]))
  return {
    items: answer.items,
    total: Number(answer.total),
    counts: Object.fromEntries(Object.entries(answer.counts ?? {}).map(([filter, counts]) => [filter, numbers(counts)])),
    page: input.page,
    filtered: Object.keys(input).some((field) => !notNarrowing.has(field) && !within.includes(field)),
    question: JSON.stringify(input),
  }
}
