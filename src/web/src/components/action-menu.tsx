import { Fragment, useRef, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { EllipsisIcon, type LucideIcon } from 'lucide-react'
import { WorkingLabel } from '@/components/pending-button'
import { Button } from '@/components/ui/button'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import type { DialogControl } from '@/hooks/use-action-preview'
import { useOpenDialog } from '@/lib/dialog-host-context'
import { returnTarget } from '@/lib/focus'

/** One entry of an `<ActionMenu>`: a link, or a dialog the menu opens. `destructive` puts it last, after a line. */
export type MenuItem = { label: string; icon?: LucideIcon; destructive?: boolean } & (
  | { to: string; state?: unknown }
  | { dialog: (control: DialogControl) => ReactNode }
)

type Props = {
  /** Names the record: "Actions for Alpha". */
  label: string
  /** `false` leaves an item out, so a list can say `can('x') && item`. */
  items: (MenuItem | false)[]
}

/**
 * The actions of one record, behind one button. Renders nothing when the user may do none of them.
 * A dialog opens above the page, so it stays when a refetch removes the row; focus then returns to this button, or
 * to the list around it when the button is gone.
 */
export function ActionMenu({ label, items }: Props) {
  const button = useRef<HTMLButtonElement>(null)
  const openDialog = useOpenDialog()
  // Labels of the items that work without their dialog on screen.
  const [working, setWorking] = useState<string[]>([])
  // Set while a dialog takes over, so the closing menu does not pull focus back to its button.
  const handedOver = useRef(false)
  const shown = items.filter((item): item is MenuItem => item !== false)
  if (shown.length === 0) return null
  const groups = [shown.filter((item) => !item.destructive), shown.filter((item) => item.destructive)].filter((g) => g.length > 0)

  return (
    // A modal menu hides the page from screen readers, but leaves its links focusable.
    <DropdownMenu modal={false}>
      <DropdownMenuTrigger asChild>
        <Button ref={button} variant="ghost" size="icon-sm" aria-label={label} aria-busy={working.length > 0}>
          <WorkingLabel working={working.length > 0}>
            <EllipsisIcon />
          </WorkingLabel>
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent
        align="end"
        className="min-w-44"
        onCloseAutoFocus={(event) => {
          if (!handedOver.current) return
          handedOver.current = false
          event.preventDefault()
        }}
      >
        {groups.map((group, i) => (
          <Fragment key={i}>
            {i > 0 && <DropdownMenuSeparator />}
            {group.map((item) => {
              const Icon = item.icon
              const content = (
                <>
                  {Icon && <Icon aria-hidden />}
                  {item.label}
                </>
              )
              const variant = item.destructive ? 'destructive' : 'default'
              return 'to' in item ? (
                <DropdownMenuItem key={item.label} variant={variant} asChild>
                  <Link to={item.to} state={item.state}>
                    {content}
                  </Link>
                </DropdownMenuItem>
              ) : (
                <DropdownMenuItem
                  key={item.label}
                  variant={variant}
                  aria-disabled={working.includes(item.label) || undefined}
                  className="aria-disabled:opacity-50"
                  onSelect={(event) => {
                    if (working.includes(item.label)) return event.preventDefault()
                    handedOver.current = true
                    openDialog(item.dialog, returnTarget(button.current), (held) =>
                      setWorking((current) => (held ? [...current, item.label] : current.filter((l) => l !== item.label))),
                    )
                  }}
                >
                  {content}
                </DropdownMenuItem>
              )
            })}
          </Fragment>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
