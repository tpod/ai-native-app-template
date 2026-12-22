import { useEffect, useMemo, useState } from 'react'
import { changedRows, type Answer } from '@/lib/changed-rows'

/** Long enough to be noticed by someone who looks up, short enough not to pile up. */
const MARK_MS = 2000

type Batch = { key: number; ids: string[] }

/**
 * The rows to highlight, each for a moment after it changed. `answer` is undefined until there is one. Memoize it: a new
 * object counts as a new answer.
 */
export function useRowMarks<T extends { id: string }>(answer: Answer<T> | undefined): ReadonlySet<string> {
  const [previous, setPrevious] = useState(answer)
  const [batches, setBatches] = useState<Batch[]>([])
  const [newest, setNewest] = useState(0)
  // While rendering, not in an effect: https://react.dev/reference/react/useState#storing-information-from-previous-renders
  if (answer && answer !== previous) {
    setPrevious(answer)
    if (previous?.question !== answer.question) setBatches([])
    else {
      const ids = changedRows(previous, answer)
      if (ids.length > 0) {
        setNewest(newest + 1)
        setBatches([...batches, { key: newest + 1, ids }])
      }
    }
  }

  useEffect(() => {
    if (newest === 0) return
    // Never cancelled: the next change would otherwise leave the rows of this one marked for good.
    setTimeout(() => setBatches((current) => current.filter(({ key }) => key !== newest)), MARK_MS)
  }, [newest])

  return useMemo(() => new Set(batches.flatMap(({ ids }) => ids)), [batches])
}
