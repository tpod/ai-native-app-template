import { useId } from 'react'
import { useInfiniteQuery } from '@tanstack/react-query'
import { historyOf } from '@/api/queries'
import { DialogButton } from '@/components/dialog-button'
import { HistoryLine } from '@/components/history-entry'
import { HistorySheet, type HistoryProps } from '@/components/history-sheet'
import { Loading, QueryError } from '@/components/load-state'

const SHOWN = 5

/**
 * The newest changes of a record, beside it on its own page, with the way to all of them. It reads the same query as
 * the panel, so the panel opens at once. Only for users who may read history.
 */
export function RecentChanges({ aggregateType, aggregateId, label }: Omit<HistoryProps, 'filter'>) {
  const heading = useId()
  const history = useInfiniteQuery(historyOf(aggregateType, aggregateId))
  const entries = history.data?.pages[0] ?? []

  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-4 rounded-lg border p-4">
      <div className="flex min-h-8 items-center justify-between gap-2">
        <h2 id={heading} className="font-medium">
          Latest changes
        </h2>
        {entries.length > 0 && (
          <DialogButton
            variant="ghost"
            size="sm"
            aria-label="Show all changes"
            dialog={(control) => <HistorySheet aggregateType={aggregateType} aggregateId={aggregateId} label={label} control={control} />}
          >
            Show all
          </DialogButton>
        )}
      </div>
      {history.error && <QueryError error={history.error} onRetry={history.refetch} />}
      {history.isPending ? (
        <Loading />
      ) : entries.length > 0 ? (
        <ol className="flex flex-col gap-3">
          {entries.slice(0, SHOWN).map((entry) => (
            <HistoryLine key={entry.id} entry={entry} />
          ))}
        </ol>
      ) : (
        !history.error && <p className="text-sm text-muted-foreground">No history recorded yet.</p>
      )}
    </section>
  )
}
