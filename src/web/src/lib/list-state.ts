/**
 * What a list shows: a search, chosen filter options and a sort, kept in the address so that reload, back and a
 * shared link keep them. Plain functions, so that they can be tested without React and reused by a server-paged list.
 */

export type Sort = { id: string; desc: boolean }

/** `filters` holds the chosen options of each filter. A filter without any shows every row. */
export type ListState = { search: string; filters: Record<string, string[]>; sort?: Sort }

export type FilterOption = { value: string; label: string }

export type ListFilter<T> = {
  /** Also its name in the address. Never `search` or `sort`. */
  id: string
  label: string
  options: FilterOption[]
  /** The options a row belongs to. A row with several, such as a user with two roles, matches each of them. */
  valuesOf: (row: T) => readonly string[]
}

export type ListConfig<T> = {
  /** The texts the search looks in. */
  searchIn: (row: T) => readonly string[]
  filters: ListFilter<T>[]
  /** Ids of the columns that may be sorted on. */
  sortable: string[]
  /** Keeps the search out of the address, for texts that may hold a secret. A link or a reload then loses it. */
  privateSearch?: boolean
}

const SEARCH = 'search'
const SORT = 'sort'

/** Unknown filter values and sort columns are dropped, so an old or hand-made address still shows a list. */
export function readListState<T>(params: URLSearchParams, config: ListConfig<T>): ListState {
  const filters: Record<string, string[]> = {}
  for (const filter of config.filters) {
    const chosen = (params.get(filter.id) ?? '').split(',')
    const values = filter.options.map((o) => o.value).filter((value) => chosen.includes(value))
    if (values.length > 0) filters[filter.id] = values
  }
  const sort = params.get(SORT) ?? ''
  const id = sort.replace(/^-/, '')
  return {
    search: params.get(SEARCH) ?? '',
    filters,
    sort: config.sortable.includes(id) ? { id, desc: sort.startsWith('-') } : undefined,
  }
}

/** A copy of `params` with the list's own parameters replaced. Defaults are left out. */
export function writeListState<T>(params: URLSearchParams, state: ListState, config: ListConfig<T>): URLSearchParams {
  const next = new URLSearchParams(params)
  const put = (key: string, value: string) => (value ? next.set(key, value) : next.delete(key))
  put(SEARCH, state.search)
  for (const filter of config.filters) {
    const chosen = state.filters[filter.id] ?? []
    put(filter.id, filter.options.filter((o) => chosen.includes(o.value)).map((o) => o.value).join(','))
  }
  put(SORT, state.sort ? `${state.sort.desc ? '-' : ''}${state.sort.id}` : '')
  return next
}

export function filterRows<T>(rows: T[], state: ListState, config: ListConfig<T>): T[] {
  return rows.filter((row) => matches(row, state, config))
}

/** How many rows each option of one filter would show, given the search and the other filters. */
export function countOptions<T>(rows: T[], state: ListState, config: ListConfig<T>, filterId: string): Record<string, number> {
  const filter = config.filters.find((f) => f.id === filterId)
  if (!filter) return {}
  const others: ListState = { ...state, filters: { ...state.filters, [filterId]: [] } }
  const counts = Object.fromEntries(filter.options.map((o) => [o.value, 0]))
  for (const row of rows) {
    if (!matches(row, others, config)) continue
    for (const value of new Set(filter.valuesOf(row))) if (value in counts) counts[value]++
  }
  return counts
}

/** A sort header goes through ascending, descending and the list's own order. */
export function nextSort(current: Sort | undefined, id: string): Sort | undefined {
  if (current?.id !== id) return { id, desc: false }
  return current.desc ? undefined : { id, desc: true }
}

/** Whether anything narrows the list. A sort does not. */
export const isFiltered = (state: ListState) =>
  state.search.trim() !== '' || Object.values(state.filters).some((values) => values.length > 0)

function matches<T>(row: T, state: ListState, config: ListConfig<T>) {
  const search = state.search.trim().toLowerCase()
  if (search && !config.searchIn(row).some((text) => text.toLowerCase().includes(search))) return false
  return config.filters.every((filter) => {
    const chosen = state.filters[filter.id] ?? []
    return chosen.length === 0 || filter.valuesOf(row).some((value) => chosen.includes(value))
  })
}
