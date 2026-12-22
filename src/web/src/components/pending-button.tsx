import type { ComponentProps } from 'react'
import { cn } from 'cn'
import { Button } from '@/components/ui/button'
import { Spinner } from '@/components/ui/spinner'

type Props = ComponentProps<typeof Button> & { pending: boolean }

/** A button that shows it is working. Its text stays in place, unseen, so the button keeps its width and its name. */
export function PendingButton({ pending, disabled, className, children, ...props }: Props) {
  return (
    <Button {...props} disabled={disabled || pending} aria-busy={pending} className={cn('relative', className)}>
      <span className={cn('inline-flex items-center gap-[inherit]', pending && 'opacity-0')}>{children}</span>
      {pending && <Spinner role={undefined} aria-label={undefined} aria-hidden className="absolute inset-0 m-auto" />}
    </Button>
  )
}
