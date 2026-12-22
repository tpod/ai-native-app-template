import { HistoryPanel, type HistoryFilter } from '@/components/history-panel'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet'
import type { DialogControl } from '@/hooks/use-action-preview'
import { focusOnClose } from '@/lib/focus'

export type HistoryProps = {
  /** The aggregate root's type name, e.g. `Project`. A child entity passes its root's type and id. */
  aggregateType: string
  aggregateId: string
  /** For a child entity: show only entries whose payload has this key and value, with a "show all" escape. */
  filter?: HistoryFilter
  /** What the panel title names, e.g. the project or task name. */
  label?: string
}

/** A record's business history in a side panel, opened by a menu item or a `<HistoryButton>`. */
export function HistorySheet({ aggregateType, aggregateId, filter, label, control }: HistoryProps & { control: DialogControl }) {
  return (
    <Sheet open={control.open} onOpenChange={control.onOpenChange}>
      <SheetContent className="w-full overflow-y-auto sm:max-w-md" onCloseAutoFocus={focusOnClose(control.returnFocus)}>
        <SheetHeader>
          <SheetTitle>Business history</SheetTitle>
          <SheetDescription className="wrap-anywhere">{label ?? `${aggregateType} ${aggregateId}`}</SheetDescription>
        </SheetHeader>
        <div className="px-4 pb-4">
          <HistoryPanel aggregateType={aggregateType} aggregateId={aggregateId} filter={filter} enabled={control.open} />
        </div>
      </SheetContent>
    </Sheet>
  )
}
