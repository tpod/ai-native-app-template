import type { ReactNode } from 'react'

type Props = {
  title: string
  description?: string
  /** Beside the title, such as a status. */
  children?: ReactNode
  /** The page's main actions, at the other end of the row. */
  actions?: ReactNode
}

/** The top of every page, with its only `<h1>`. The tab's name comes from `usePageTitle`. */
export function PageHeader({ title, description, children, actions }: Props) {
  return (
    <div className="flex flex-wrap items-end justify-between gap-4">
      <div className="flex min-w-0 flex-col gap-1">
        <div className="flex flex-wrap items-center gap-3">
          <h1 className="min-w-0 text-2xl font-semibold wrap-anywhere">{title}</h1>
          {children}
        </div>
        {description && <p className="text-sm text-muted-foreground">{description}</p>}
      </div>
      {actions}
    </div>
  )
}
