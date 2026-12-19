import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { runQuery, type QueryResult } from '@/api/actions'
import { LoadError, Loading } from '@/components/load-state'
import { ProblemAlert } from '@/components/problem-alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle, SheetTrigger } from '@/components/ui/sheet'
import { relativeTime } from '@/lib/relative-time'

type Delivery = QueryResult<'list_outbox_deliveries'>[number]

/** The newest deliveries shown; there is no paging. */
const LIMIT = 50
const REFRESH_MS = 2000

type Props = { subscriptionId: string; label: string }

/** Opens one webhook's newest deliveries in a side panel, refreshed while it is open. */
export function WebhookDeliveriesButton({ subscriptionId, label }: Props) {
  const [open, setOpen] = useState(false)
  // Reading dataUpdatedAt re-renders on every poll, even an unchanged one, so relative times stay current.
  const { data, isPending, error, refetch, dataUpdatedAt } = useQuery({
    queryKey: ['deliveries', subscriptionId],
    queryFn: () => runQuery('list_outbox_deliveries', { subscriber: `webhook:${subscriptionId}`, limit: LIMIT }),
    enabled: open,
    refetchInterval: open ? REFRESH_MS : false,
  })

  return (
    <Sheet open={open} onOpenChange={setOpen}>
      <SheetTrigger asChild>
        <Button size="sm" variant="outline" aria-label={`Deliveries to ${label}`}>
          Deliveries
        </Button>
      </SheetTrigger>
      <SheetContent className="w-full overflow-y-auto sm:max-w-md">
        <SheetHeader>
          <SheetTitle>Deliveries</SheetTitle>
          <SheetDescription className="break-all">{label}</SheetDescription>
        </SheetHeader>
        <div className="px-4 pb-4">
          {error ? (
            <LoadError error={error} onRetry={refetch} />
          ) : isPending ? (
            <Loading />
          ) : 'problem' in data ? (
            <ProblemAlert problem={data.problem} />
          ) : data.data.length === 0 ? (
            <p className="text-muted-foreground">No deliveries yet.</p>
          ) : (
            <ol className="flex flex-col gap-3">
              {data.data.map((d) => (
                <DeliveryItem key={d.id} delivery={d} now={dataUpdatedAt} />
              ))}
            </ol>
          )}
        </div>
      </SheetContent>
    </Sheet>
  )
}

function DeliveryItem({ delivery: d, now }: { delivery: Delivery; now: number }) {
  const attempts = Number(d.attempts)
  const retrying = d.status === 'pending' && attempts > 0
  return (
    <li className="flex flex-col gap-1 rounded-lg border p-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="font-medium">{d.event}</span>
        <Badge variant={d.status === 'dead' ? 'destructive' : d.status === 'done' ? 'default' : 'secondary'}>
          {retrying ? 'retrying' : d.status.replace('_', ' ')}
        </Badge>
      </div>
      <p className="text-xs text-muted-foreground">
        id {d.id} · {attempts} {attempts === 1 ? 'attempt' : 'attempts'}
        {d.completedAt && ` · delivered ${relativeTime(d.completedAt, now)}`}
        {retrying && ` · next attempt ${relativeTime(d.nextAttemptAt, now)}`}
      </p>
      {d.lastError && <p className="text-sm break-words text-destructive">{d.lastError}</p>}
    </li>
  )
}
