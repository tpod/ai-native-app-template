/** What a list shows, and what was asked to get it. */
export type Answer<T extends { id: string }> = {
  /** Only two answers to the same question can be compared: another sort or filter gives other rows without any change. */
  question: string
  rows: T[]
  /** For one page of a longer list. */
  paging?: { page: number; total: number }
}

/**
 * Ids of the rows in `after` that changed or appeared since `before`.
 *
 * On one page of a list, a row can also appear because another one came or went on an earlier page. Such a row is at an
 * edge of the page, where it looks the same as a new one, so it is left out: at the start of any page but the first,
 * and at the end unless the list grew.
 */
export function changedRows<T extends { id: string }>(before: Answer<T>, after: Answer<T>): string[] {
  if (before.question !== after.question) return []
  // By content: a refetch keeps the same object only for a row that is still at the same place in the list.
  const known = new Map(before.rows.map((row) => [row.id, JSON.stringify(row)]))
  const { rows, paging } = after
  const firstKnown = rows.findIndex((row) => known.has(row.id))
  const lastKnown = rows.findLastIndex((row) => known.has(row.id))
  const grew = !paging || paging.total > (before.paging?.total ?? 0)

  const mayHaveMoved = (index: number) => {
    if (!paging) return false
    if (paging.page > 1 && (firstKnown === -1 || index < firstKnown)) return true
    return index > lastKnown && !grew
  }

  return rows
    .filter((row, index) => (known.has(row.id) ? known.get(row.id) !== JSON.stringify(row) : !mayHaveMoved(index)))
    .map((row) => row.id)
}
