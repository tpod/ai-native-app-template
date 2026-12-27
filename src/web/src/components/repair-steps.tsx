import { CheckIcon } from 'lucide-react'
import { cn } from 'cn'
import type { Repair } from '@/lib/repair-items'

/**
 * What has happened to a repair, and what comes next. A routine repair needs no investigation, so it has no such step.
 * A tenant sees an investigation only once its findings were sent, so after the work is done theirs may be missing for good.
 */
function stepsOf({ status, urgency, investigation, canManage }: Repair) {
  const done = status === 'work_done' || status === 'closed'
  const mayNeedOne = urgency !== 'routine' && (canManage || !done)
  return [
    { label: 'Reported', done: true },
    { label: 'Assessed', done: status !== 'reported' },
    ...(investigation || mayNeedOne ? [{ label: 'Investigated', done: investigation !== null }] : []),
    { label: 'Work done', done },
    { label: 'Closed', done: status === 'closed' },
  ]
}

export function RepairSteps({ repair }: { repair: Repair }) {
  const steps = stepsOf(repair)
  const next = steps.findIndex((step) => !step.done)
  return (
    <ol aria-label="Progress" className="flex flex-col gap-2 text-sm sm:flex-row sm:flex-wrap sm:gap-x-6">
      {steps.map(({ label, done }, i) => (
        <li key={label} aria-current={i === next ? 'step' : undefined} className="flex items-center gap-2">
          <span
            aria-hidden
            className={cn(
              'flex size-5 items-center justify-center rounded-full border',
              done && 'border-primary bg-primary text-primary-foreground',
              i === next && 'border-primary',
            )}
          >
            {done && <CheckIcon className="size-3" />}
          </span>
          <span className={cn(!done && i !== next && 'text-muted-foreground', i === next && 'font-medium')}>{label}</span>
          <span className="sr-only">{done ? 'done' : 'not yet'}</span>
        </li>
      ))}
    </ol>
  )
}
