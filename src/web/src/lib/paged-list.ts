import type { QueryInput, QueryName, QueryResult } from '@/api/actions'
import type { LoadedPage } from '@/api/loaded-page'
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

/** The last page of a list. An empty list has one page. */
export const lastPage = (total: number) => Math.max(1, Math.ceil(total / PAGE_SIZE))

/** Which rows are shown, such as "26–50 of 120". */
export function rangeText({ items, total, page }: Pick<LoadedPage<unknown>, 'items' | 'total' | 'page'>) {
  if (items.length === 0) return `0 of ${total}`
  const before = (page - 1) * PAGE_SIZE
  return `${before + 1}–${before + items.length} of ${total}`
}
