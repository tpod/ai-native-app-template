import type { ReactNode } from 'react'
import { cn } from 'cn'
import { Badge } from '@/components/ui/badge'

const dots = { success: 'bg-success', warning: 'bg-warning', neutral: 'bg-muted-foreground' }

type Props = { tone: keyof typeof dots; children: ReactNode }

/** The state of a record. The word says it; the dot only makes it quick to spot in a list. */
export function StatusBadge({ tone, children }: Props) {
  return (
    <Badge variant="outline">
      <span aria-hidden className={cn('size-1.5 rounded-full', dots[tone])} />
      {children}
    </Badge>
  )
}
