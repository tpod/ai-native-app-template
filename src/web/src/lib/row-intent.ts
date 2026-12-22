import { HOVER_MS } from '@/lib/cache-config'

export type RowIntent = {
  /** The mouse is over the row. It may only be passing. */
  enter(id: string): void
  leave(): void
  /** Focus is in the row, or it is pressed. */
  act(id: string): void
}

/** Turns what the user does with the rows of a list into the ids of records they are likely to open. */
export function createRowIntent(prefetch: (id: string) => void): RowIntent {
  let timer: ReturnType<typeof setTimeout> | undefined
  const leave = () => clearTimeout(timer)
  return {
    enter(id) {
      leave()
      timer = setTimeout(() => prefetch(id), HOVER_MS)
    },
    leave,
    act(id) {
      leave()
      prefetch(id)
    },
  }
}
