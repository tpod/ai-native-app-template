import { useRef, useState } from 'react'
import { History } from 'lucide-react'
import { HistorySheet, type HistoryProps } from '@/components/history-sheet'
import { Button } from '@/components/ui/button'
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip'
import { useCan } from '@/lib/session-context'

/**
 * A small icon button that opens the entity's business history in a side panel, for a record without an
 * `<ActionMenu>` (which offers the same through `historyItem`). It hides itself from users who may not read history.
 */
export function HistoryButton(props: HistoryProps) {
  const [open, setOpen] = useState(false)
  const button = useRef<HTMLButtonElement>(null)
  if (!useCan()('history.read')) return null
  return (
    <>
      <Tooltip>
        <TooltipTrigger asChild>
          <Button
            ref={button}
            variant="ghost"
            size="icon-sm"
            aria-label={props.label ? `Business history of ${props.label}` : 'Business history'}
            onClick={() => setOpen(true)}
          >
            <History />
          </Button>
        </TooltipTrigger>
        <TooltipContent>Business history</TooltipContent>
      </Tooltip>
      <HistorySheet {...props} control={{ open, onOpenChange: setOpen, returnFocus: () => button.current }} />
    </>
  )
}
