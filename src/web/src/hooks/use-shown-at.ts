import { useState } from 'react'

/**
 * When the data on screen was read, for a query with `keepPreviousData`. While the previous data stays, the query's own
 * `dataUpdatedAt` is 0, because it belongs to the answer that is still to come.
 */
export function useShownAt({ dataUpdatedAt, isPlaceholderData }: { dataUpdatedAt: number; isPlaceholderData: boolean }) {
  const [shownAt, setShownAt] = useState(dataUpdatedAt)
  if (dataUpdatedAt > 0 && !isPlaceholderData && shownAt !== dataUpdatedAt) setShownAt(dataUpdatedAt)
  return isPlaceholderData ? shownAt : dataUpdatedAt
}
