import { useEffect, useMemo, useState } from 'react'
import { changedRows, type Answer } from '@/lib/changed-rows'

/** Long enough to be noticed by someone who looks up, short enough not to pile up. */
const MARK_MS = 2000

type Batch = { key: number; ids: string[] }

/**
 * The rows to highlight, each for a moment after it changed. `answer` is undefined until there is one. Memoize it: a new
 * object counts as a new answer.
 *
 * After a change of question or a failed request, the first rows may come from the cache, from before changes that are
 * old by now. So nothing is marked until `fetching` has ended once.
 */
export function useRowMarks<T extends { id: string }>(answer: Answer<T> | undefined, fetching = false): ReadonlySet<string> {
  const [previous, setPrevious] = useState(answer)
  const [catchingUp, setCatchingUp] = useState(false)
  const [batches, setBatches] = useState<Batch[]>([])
  const [newest, setNewest] = useState(0)
  // While rendering, not in an effect: https://react.dev/reference/react/useState#storing-information-from-previous-renders
  if (catchingUp && !fetching) setCatchingUp(false)
  if (answer !== previous) {
    setPrevious(answer)
    // Without an answer, such as after a failed request, there is nothing left to compare the next one with.
    if (!answer || previous?.question !== answer.question) {
      setBatches([])
      setCatchingUp(fetching)
    } else if (!catchingUp) {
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
