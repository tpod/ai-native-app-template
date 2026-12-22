import { useState } from 'react'
import { cn } from 'cn'
import { RelativeTime } from '@/components/relative-time'
import { Spinner } from '@/components/ui/spinner'
import { isFromStore } from '@/lib/stored-pages'

type Props = {
  /** `dataUpdatedAt` of the query. */
  updatedAt: number
  /** The request for newer data failed. */
  failed: boolean
}

/** Says that a page shows data from an earlier visit: that newer data is coming, or how old it is when none came. */
export function StoredNote({ updatedAt, failed }: Props) {
  const isShown = isFromStore(updatedAt)
  const [wasShown, setWasShown] = useState(isShown)
  if (isShown && !wasShown) setWasShown(true)
  // Its room stays once it was there, so that the rows below do not jump when it goes.
  if (!wasShown) return null
  return (
    <p
      className={cn(
        'flex h-5 items-center gap-2 text-sm text-muted-foreground transition-[opacity,visibility] duration-200 ease-out',
        !isShown && 'invisible opacity-0',
      )}
    >
      {isShown && failed ? (
        <span>
          From <RelativeTime iso={new Date(updatedAt).toISOString()} />
        </span>
      ) : (
        <>
          {isShown && <Spinner role={undefined} aria-label={undefined} aria-hidden />}
          Updating…
        </>
      )}
    </p>
  )
}
