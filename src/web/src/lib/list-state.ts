/**
 * What a list shows: a search, chosen filter options, a sort and a page, kept in the address so that reload, back and a
 * shared link keep them. Plain functions, so that they can be tested without React and used by both kinds of list: one
 * that is loaded in full (`<ListView>`) and one that the server pages (`<PagedListView>`).
 */

export type Sort = { id: string; desc: boolean }

/**
 * `filters` holds the chosen options of each filter. A filter without any shows every row. `page` starts at 1, and a
 * list that is not paged is always on it.
 */
export type ListState = { search: string; filters: Record<string, string[]>; sort?: Sort; page: number }

export type FilterOption = { value: string; label: string }

export type FilterChoice = {
  /** Also its name in the address. Never `search`, `sort` or `page`. */
  id: string
  label: string
  options: FilterOption[]
}

/** A filter over rows that are all loaded. */
export type ListFilter<T> = FilterChoice & {
  /** The options a row belongs to. A row with several, such as a user with two roles, matches each of them. */
  valuesOf: (row: T) => readonly string[]
}

/** What reading and writing the address needs to know about a list. */
export type ListSettings = {
  filters: FilterChoice[]
  /** Ids of the columns that may be sorted on. */
  sortable: string[]
  /** Keeps the search out of the address, for texts that may hold a secret. A link or a reload then loses it. */
  privateSearch?: boolean
  /** The server pages the list. */
  paged?: boolean
  /** Goes before the names of its parameters in the address, for a second list on one page: `repairs.` */
  prefix?: string
}

/** A list whose rows are all loaded. */
export type ListConfig<T> = Omit<ListSettings, 'filters'> & {
  /** The texts the search looks in. */
  searchIn: (row: T) => readonly string[]
  filters: ListFilter<T>[]
}

/** A list with no more rows than this fits on a screen, so it shows no search, filters or column menu. */
export const SMALL_LIST = 10

/** The longest search the Api accepts for a paged list. */
export const MAX_SEARCH = 200

const SEARCH = 'search'
const SORT = 'sort'
const PAGE = 'page'

/** At most six digits, which stays below the Api's highest page. */
const PAGE_NUMBER = /^[1-9]\d{0,5}$/

/** Unknown filter values, sort columns and pages are dropped, so an old or hand-made address still shows a list. */
export function readListState(params: URLSearchParams, settings: ListSettings): ListState {
  const get = (name: string) => params.get(`${settings.prefix ?? ''}${name}`) ?? ''
  const filters: Record<string, string[]> = {}
  for (const filter of settings.filters) {
    const chosen = get(filter.id).split(',')
    const values = filter.options.map((o) => o.value).filter((value) => chosen.includes(value))
    if (values.length > 0) filters[filter.id] = values
  }
  const sort = get(SORT)
  const id = sort.replace(/^-/, '')
  const search = get(SEARCH)
  const page = get(PAGE)
  return {
    search: settings.paged ? acceptedSearch(search) : search,
    filters,
    sort: settings.sortable.includes(id) ? { id, desc: sort.startsWith('-') } : undefined,
    page: settings.paged && PAGE_NUMBER.test(page) ? Number(page) : 1,
  }
}

/**
 * The search without what the Api refuses: a NUL character, and more than `MAX_SEARCH` characters between the spaces
 * around it. A cut never leaves half of a character that takes two, such as an emoji.
 */
function acceptedSearch(search: string) {
  const text = search.replaceAll('\0', '')
  if (text.trim().length <= MAX_SEARCH) return text
  return text.trimStart().slice(0, MAX_SEARCH).replace(/[\uD800-\uDBFF]$/, '')
}

/** A copy of `params` with the list's own parameters replaced. Defaults are left out. */
export function writeListState(params: URLSearchParams, state: ListState, settings: ListSettings): URLSearchParams {
  const next = new URLSearchParams(params)
  const put = (name: string, value: string) => {
    const key = `${settings.prefix ?? ''}${name}`
    if (value) next.set(key, value)
    else next.delete(key)
  }
  put(SEARCH, state.search)
  for (const filter of settings.filters) {
    const chosen = state.filters[filter.id] ?? []
    put(filter.id, filter.options.filter((o) => chosen.includes(o.value)).map((o) => o.value).join(','))
  }
  put(SORT, state.sort ? `${state.sort.desc ? '-' : ''}${state.sort.id}` : '')
  if (settings.paged) put(PAGE, state.page > 1 ? String(state.page) : '')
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
