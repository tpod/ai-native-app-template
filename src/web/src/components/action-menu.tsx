import { Fragment, useRef, useState, type ReactNode } from 'react'
import { Link } from 'react-router'
import { EllipsisIcon, type LucideIcon } from 'lucide-react'
import type { ActionName } from '@/api/actions'
import { Hint } from '@/components/hint'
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
import { useRuleBlocks } from '@/hooks/use-rule-blocks'
import { useOpenDialog } from '@/lib/dialog-host-context'
import { returnTarget } from '@/lib/focus'

/** One entry of an `<ActionMenu>`: a link, or a dialog the menu opens. `destructive` puts it last, after a line. */
export type MenuItem = {
  label: string
  icon?: LucideIcon
  destructive?: boolean
  /** Why the record's state does not allow it now: "This project is archived." The item then shows it and does nothing. */
  blocked?: string | false
  /** The action it runs. With the menu's `subject`, a hard business rule that is broken now blocks the item. */
  action?: ActionName
} & (
  | { to: string; state?: unknown }
  | { dialog: (control: DialogControl) => ReactNode }
)

type Props = {
  /** Names the record: "Actions for Alpha". */
  label: string
  /** `false` leaves an item out, so a list can say `can('x') && item`. */
  items: (MenuItem | false)[]
  /** The record, to read which business rules stand in the way when the menu opens. */
  subject?: { type: string; id: string }
}

/**
 * The actions of one record, behind one button. Renders nothing when the user may do none of them. What the user may do
 * but the record does not allow now stays, with the reason, so that nobody has to look for it.
 * A dialog opens above the page, so it stays when a refetch removes the row; focus then returns to this button, or
 * to the list around it when the button is gone.
 */
export function ActionMenu({ label, items, subject }: Props) {
  const button = useRef<HTMLButtonElement>(null)
  const openDialog = useOpenDialog()
  // Labels of the items that work without their dialog on screen.
  const [working, setWorking] = useState<string[]>([])
  const [open, setOpen] = useState(false)
  const blockedBy = useRuleBlocks(open && items.some((item) => item && item.action) ? subject : undefined)
  // Set while a dialog takes over, so the closing menu does not pull focus back to its button.
  const handedOver = useRef(false)
  const shown = items.filter((item): item is MenuItem => item !== false)
  if (shown.length === 0) return null
  const groups = [shown.filter((item) => !item.destructive), shown.filter((item) => item.destructive)].filter((g) => g.length > 0)

  return (
    // A modal menu hides the page from screen readers, but leaves its links focusable.
    <DropdownMenu modal={false} open={open} onOpenChange={setOpen}>
      <Hint text="Actions">
        <DropdownMenuTrigger asChild>
          <Button ref={button} variant="ghost" size="icon-sm" aria-label={label} aria-busy={working.length > 0 || undefined}>
            <WorkingLabel working={working.length > 0}>
              <EllipsisIcon />
            </WorkingLabel>
          </Button>
        </DropdownMenuTrigger>
      </Hint>
      <DropdownMenuContent
        align="end"
        className="max-w-72 min-w-44"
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
              const variant = item.destructive ? 'destructive' : 'default'
              const blocked = item.blocked || (item.action && blockedBy[item.action])
              const content = (
                <>
                  {Icon && <Icon aria-hidden />}
                  {item.label}
                </>
              )
              if (blocked || ('dialog' in item && working.includes(item.label))) {
                return (
                  // Not Radix's `disabled`: the keyboard would skip the item, and the reason with it.
                  <DropdownMenuItem
                    key={item.label}
                    aria-disabled
                    className="items-start text-muted-foreground"
                    onSelect={(event) => event.preventDefault()}
                  >
                    {Icon && <Icon aria-hidden className="mt-0.5" />}
                    <span className="flex min-w-0 flex-col">
                      {item.label} {blocked && <span className="text-xs wrap-anywhere">{blocked}</span>}
                    </span>
                  </DropdownMenuItem>
                )
              }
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
                  onSelect={() => {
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
