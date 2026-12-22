import { ChevronLeftIcon, ChevronRightIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'

type Props = {
  /** From 1. */
  page: number
  last: number
  onPage: (page: number) => void
}

const quiet = 'aria-disabled:opacity-50'

/** Previous, next and which page is shown. A list with a single page has none. */
export function Pager({ page, last, onPage }: Props) {
  if (last === 1) return null

  // `aria-disabled` instead of `disabled`: a button that is disabled while it has focus loses it, and the keyboard with it.
  const atStart = page <= 1
  const atEnd = page >= last
  return (
    <nav aria-label="Pages" className="flex items-center justify-end gap-2">
      <p className="mr-2 text-sm text-muted-foreground tabular-nums">
        Page {page} of {last}
      </p>
      <Button variant="outline" size="sm" className={quiet} aria-disabled={atStart} onClick={() => !atStart && onPage(page - 1)}>
        <ChevronLeftIcon aria-hidden />
        Previous
      </Button>
      <Button variant="outline" size="sm" className={quiet} aria-disabled={atEnd} onClick={() => !atEnd && onPage(page + 1)}>
        Next
        <ChevronRightIcon aria-hidden />
      </Button>
    </nav>
  )
}
