import { StatusBadge } from '@/components/status-badge'
import { usePassed } from '@/hooks/use-passed'
import { formatEndOfDay, formatMoment } from '@/lib/app-time'

type Props = {
  /** What must have happened by then: "Make safe". */
  duty: string
  /** The first moment that is too late. */
  at: string
  /** It ends with a day, so the page names the last day that is in time. Otherwise it names the hour. */
  wholeDay: boolean
}

/** "Make safe by 9 Jan 2026, end of day", and whether that has passed. */
export function Deadline({ duty, at, wholeDay }: Props) {
  const late = usePassed(at)
  return (
    <span className="inline-flex flex-wrap items-center gap-x-2 gap-y-1 whitespace-normal">
      <span>
        {duty} by <time dateTime={at}>{wholeDay ? `${formatEndOfDay(at)}, end of day` : formatMoment(at)}</time>
      </span>
      {late && <StatusBadge tone="warning">overdue</StatusBadge>}
    </span>
  )
}
