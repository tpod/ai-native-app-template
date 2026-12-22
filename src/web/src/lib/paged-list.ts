import type { QueryInput, QueryName, QueryResult } from '@/api/actions'
import type { FilterChoice, ListState } from '@/lib/list-state'

/** What a list that the server pages asks for, and what it shows of the answer. */

export const PAGE_SIZE = 25

/** Queries that answer with one page: `items`, `total` and `counts`. */
export type PagedQueryName = {
  [N in QueryName]: QueryResult<N> extends { items: unknown[]; total: unknown; counts: unknown } ? N : never
}[QueryName]

export type PagedRow<N extends PagedQueryName> = QueryResult<N> extends { items: (infer Row extends { id: string })[] } ? Row : never

type SharedField = 'page' | 'pageSize' | 'search' | 'sort' | 'descending' | 'includeCounts'
type FilterField<N extends PagedQueryName> = Exclude<keyof QueryInput<N>, SharedField>
type FilterValue<N extends PagedQueryName, F extends FilterField<N>> =
  NonNullable<QueryInput<N>[F]> extends readonly (infer V)[] ? V : never

/** A filter of the query: its id is a field of the input, and its options are values that field takes. */
export type PagedFilter<N extends PagedQueryName> = {
  [F in FilterField<N>]: { id: F; label: string; options: { value: FilterValue<N, F>; label: string }[] }
}[FilterField<N>]

/** For each column that can be sorted, by its id, the query's own name for that sort. */
export type PagedSorts<N extends PagedQueryName> = Record<string, QueryInput<N> extends { sort?: infer Sort } ? Extract<Sort, string> : never>

export type PageInput = {
  page: number
  pageSize: number
  includeCounts: true
  search?: string
  sort?: string
  descending?: boolean
  /** The chosen values of each filter. */
  [filter: string]: unknown
}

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

export function toPageInput(state: ListState, filters: FilterChoice[], sorts: Record<string, string>): PageInput {
  const input: PageInput = { page: state.page, pageSize: PAGE_SIZE, includeCounts: true }
  const search = state.search.trim()
  if (search) input.search = search
  for (const { id } of filters) if (state.filters[id]?.length) input[id] = state.filters[id]
  if (state.sort) {
    input.sort = sorts[state.sort.id]
    input.descending = state.sort.desc
  }
  return input
}

/** What a list asks for that shows its first page as it comes: the page its link in the menu opens. */
export const firstPage: PageInput = { page: 1, pageSize: PAGE_SIZE, includeCounts: true }

/** Every other field of the input narrows the list: the search or a filter. */
const notNarrowing = new Set(['page', 'pageSize', 'includeCounts', 'sort', 'descending'])

export function toLoadedPage<T>(answer: PageAnswer<T>, input: PageInput): LoadedPage<T> {
  const numbers = (counts: Record<string, number | string>) =>
    Object.fromEntries(Object.entries(counts).map(([option, count]) => [option, Number(count)]))
  return {
    items: answer.items,
    total: Number(answer.total),
    counts: Object.fromEntries(Object.entries(answer.counts ?? {}).map(([filter, counts]) => [filter, numbers(counts)])),
    page: input.page,
    filtered: Object.keys(input).some((field) => !notNarrowing.has(field)),
    question: JSON.stringify(input),
  }
}

/** The last page of a list. An empty list has one page. */
export const lastPage = (total: number) => Math.max(1, Math.ceil(total / PAGE_SIZE))

/** Which rows are shown, such as "26–50 of 120". */
export function rangeText({ items, total, page }: Pick<LoadedPage<unknown>, 'items' | 'total' | 'page'>) {
  if (items.length === 0) return `0 of ${total}`
  const before = (page - 1) * PAGE_SIZE
  return `${before + 1}–${before + items.length} of ${total}`
}
