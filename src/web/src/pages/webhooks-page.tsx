import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { HistoryButton } from '@/components/history-button'
import { LoadError, Loading } from '@/components/load-state'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { ProblemAlert } from '@/components/problem-alert'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip'
import { WebhookCreateDialog } from '@/components/webhook-create-dialog'
import { WebhookDeliveriesButton } from '@/components/webhook-deliveries-button'
import { WebhookSecretDialog } from '@/components/webhook-secret-dialog'
import { usePageTitle } from '@/hooks/use-page-title'
import { relativeTime } from '@/lib/relative-time'
import { useCan } from '@/lib/session-context'

type Webhook = QueryResult<'list_webhook_subscriptions'>[number]

const columns: DataTableColumn<Webhook>[] = [
  {
    accessorKey: 'url',
    header: 'URL',
    cell: ({ row }) => (
      <Tooltip>
        <TooltipTrigger asChild>
          <span className="block max-w-64 truncate" tabIndex={0}>
            {row.original.url}
          </span>
        </TooltipTrigger>
        <TooltipContent className="break-all">{row.original.url}</TooltipContent>
      </Tooltip>
    ),
  },
  {
    accessorKey: 'events',
    header: 'Events',
    enableSorting: false,
    cell: ({ row }) =>
      row.original.events.includes('*') ? (
        'every event'
      ) : (
        <div className="flex flex-wrap gap-1">
          {row.original.events.map((e) => (
            <Badge key={e} variant="secondary">
              {e}
            </Badge>
          ))}
        </div>
      ),
  },
  { accessorKey: 'createdAt', header: 'Created', cell: ({ row }) => relativeTime(row.original.createdAt) },
  {
    id: 'actions',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <RowActions webhook={row.original} />,
  },
]

function RowActions({ webhook }: { webhook: Webhook }) {
  const can = useCan()
  return (
    <div className="flex items-center gap-2 md:justify-end">
      {can('outbox.read') && <WebhookDeliveriesButton subscriptionId={webhook.id} label={webhook.url} />}
      <HistoryButton aggregateType="WebhookSubscription" aggregateId={webhook.id} label={webhook.url} />
      {can('webhooks.manage') && (
        <PreviewConfirmDialog
          action="delete_webhook_subscription"
          input={{ subscriptionId: webhook.id }}
          title="Delete webhook"
          done="Webhook deleted"
          destructive
          trigger={
            <Button size="sm" variant="outline" aria-label={`Delete ${webhook.url}`}>
              Delete
            </Button>
          }
        />
      )}
    </div>
  )
}

/** Webhook subscriptions: where the app sends its events. */
export default function WebhooksPage() {
  usePageTitle('Webhooks')
  const can = useCan()
  // Only here, never in a query cache: the server does not return it again.
  const [secret, setSecret] = useState<string | null>(null)
  const { data, error, refetch } = useQuery({
    queryKey: ['webhooks'],
    queryFn: () => runQuery('list_webhook_subscriptions', {}),
  })

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-4">
        <h1 className="text-2xl font-semibold">Webhooks</h1>
        {can('webhooks.manage') && <WebhookCreateDialog onCreated={setSecret} />}
      </div>
      <WebhookSecretDialog secret={secret} onClose={() => setSecret(null)} />
      {error && <LoadError error={error} onRetry={refetch} />}
      {!data ? (
        !error && <Loading />
      ) : 'problem' in data ? (
        <ProblemAlert problem={data.problem} />
      ) : (
        <DataTable columns={columns} data={data.data} emptyText="No webhooks yet." />
      )}
    </div>
  )
}
