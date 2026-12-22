import type { ComponentProps, ReactNode } from 'react'
import { cn } from 'cn'
import { Button } from '@/components/ui/button'
import { Spinner } from '@/components/ui/spinner'

type Props = ComponentProps<typeof Button> & { pending: boolean }

/** A button that shows it is working. */
export function PendingButton({ pending, disabled, children, ...props }: Props) {
  return (
    <Button {...props} disabled={disabled || pending} aria-busy={pending}>
      <WorkingLabel working={pending}>{children}</WorkingLabel>
    </Button>
  )
}

/** What a button says, under a spinner while it works. The text stays in place, unseen, so the button keeps its width and its name. */
export function WorkingLabel({ working, children }: { working: boolean; children: ReactNode }) {
  return (
    <span className="relative inline-flex items-center gap-[inherit]">
      <span className={cn('inline-flex items-center gap-[inherit]', working && 'opacity-0')}>{children}</span>
      {working && <Spinner role={undefined} aria-label={undefined} aria-hidden className="absolute inset-0 m-auto" />}
    </span>
  )
}
