import { StatusBadge } from '@/components/status-badge'
import { formatDate, today } from '@/lib/app-time'

/** The last day a certificate is valid, and that it has passed. */
export function ValidUntil({ date }: { date: string }) {
  return (
    <span className="inline-flex flex-wrap items-center gap-2">
      {formatDate(date)}
      {date < today() && <StatusBadge tone="warning">expired</StatusBadge>}
    </span>
  )
}
