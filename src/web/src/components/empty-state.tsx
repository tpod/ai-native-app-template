import type { ReactNode } from 'react'
import type { LucideIcon } from 'lucide-react'
import { Empty, EmptyContent, EmptyDescription, EmptyHeader, EmptyMedia, EmptyTitle } from '@/components/ui/empty'

type Props = {
  icon: LucideIcon
  title: string
  description?: ReactNode
  /** The way on: create the first one, clear the filters, try again. */
  action?: ReactNode
  /** 1 when nothing above it names the page, as on a record that could not be loaded. */
  level?: 1 | 2
}

/** One layout for an empty list, nothing matching, not found, no access and no answer from the server. */
export function EmptyState({ icon: Icon, title, description, action, level = 2 }: Props) {
  const Heading = level === 1 ? 'h1' : 'h2'
  return (
    <Empty className="border">
      <EmptyHeader>
        <EmptyMedia variant="icon">
          <Icon aria-hidden />
        </EmptyMedia>
        <EmptyTitle className={level === 1 ? 'text-lg' : undefined}>
          <Heading>{title}</Heading>
        </EmptyTitle>
        {description && <EmptyDescription>{description}</EmptyDescription>}
      </EmptyHeader>
      {action && <EmptyContent>{action}</EmptyContent>}
    </Empty>
  )
}
