import { SMALL_LIST } from '@/lib/cache-config'
import { lastPage } from '@/lib/paged-list'

/** Whose records a list loads ahead: of no rows, of every row once it is filtered, of every row, or of the first few. */
export type Rows = 'none' | 'filtered' | 'page' | number

type Shown = {
  ids: string[]
  /** All rows of the list, also on other pages. */
  total: number
  /** Whether a search or a filter narrowed it. */
  filtered: boolean
  rows: Rows
}

/** Ids of the rows whose records to load. A short list loads all of them, whatever `rows` says: the next click is likely one. */
export function rowsToPrefetch({ ids, total, filtered, rows }: Shown): string[] {
  if (total <= SMALL_LIST || rows === 'page') return ids
  if (typeof rows === 'number') return ids.slice(0, rows)
  return rows === 'filtered' && filtered ? ids : []
}

export function nextPage(page: number, total: number): number | undefined {
  return page < lastPage(total) ? page + 1 : undefined
}
