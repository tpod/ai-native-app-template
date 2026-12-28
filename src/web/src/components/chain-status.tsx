import { cn } from 'cn'
import type { ChainChange, ChainStatus } from '@/api/queries'
import { usePassed } from '@/hooks/use-passed'
import { statusText } from '@/lib/chain'
import { NEVER } from '@/lib/relative-time'

const dots = { success: 'bg-success', warning: 'bg-warning', neutral: 'bg-muted-foreground' }

/** Whether a chain is over, and what comes next. A screen reader hears it change. */
export function ChainStatusBox({ status, changes }: { status: ChainStatus; changes: ChainChange[] }) {
  const overdue = usePassed(status.nextAt ?? NEVER)
  const { tone, title, text, counts } = statusText(status, changes, overdue)
  return (
    <div role="status" className="flex gap-3 rounded-lg bg-muted p-3 text-sm">
      <span aria-hidden className={cn('mt-1.5 size-2 shrink-0 rounded-full', dots[tone])} />
      <div className="flex min-w-0 flex-col gap-0.5">
        <p className="font-medium">{title}</p>
        {text && <p className="wrap-anywhere">{text}</p>}
        <p className="text-xs text-muted-foreground">{counts}</p>
      </div>
    </div>
  )
}
