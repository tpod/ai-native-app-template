import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { SendIcon, Trash2Icon, WebhookIcon } from 'lucide-react'
import type { QueryResult } from '@/api/actions'
import { webhookList } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { ListView } from '@/components/list-view'
import { QueryView } from '@/components/query-view'
import { ListSkeleton } from '@/components/skeletons'
import { PageHeader } from '@/components/page-header'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { Badge } from '@/components/ui/badge'
import { RelativeTime } from '@/components/relative-time'
import { TruncatedText } from '@/components/truncated-text'
import { WebhookCreateDialog } from '@/components/webhook-create-dialog'
import { WebhookDeliveriesSheet } from '@/components/webhook-deliveries-sheet'
import { WebhookSecretDialog } from '@/components/webhook-secret-dialog'
import { usePageTitle } from '@/hooks/use-page-title'
import { historyItem } from '@/lib/history-item'
import { useCan } from '@/lib/session-context'

type Webhook = QueryResult<'list_webhook_subscriptions'>[number]

const columns: DataTableColumn<Webhook>[] = [
  {
    accessorKey: 'url',
    header: 'URL',
    cell: ({ row }) => <TruncatedText>{row.original.url}</TruncatedText>,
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
  { accessorKey: 'createdAt', header: 'Created', cell: ({ row }) => <RelativeTime iso={row.original.createdAt} /> },
  {
    id: 'actions',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <RowActions webhook={row.original} />,
  },
]

const changesOf = { type: 'WebhookSubscription' }

const searchIn = (webhook: Webhook) => [webhook.url]

function RowActions({ webhook }: { webhook: Webhook }) {
  const can = useCan()
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${webhook.url}`}
        items={[
          can('outbox.read') && {
            label: 'Deliveries',
            icon: SendIcon,
            dialog: (control) => <WebhookDeliveriesSheet subscriptionId={webhook.id} label={webhook.url} control={control} />,
          },
          historyItem({ aggregateType: 'WebhookSubscription', aggregateId: webhook.id, label: webhook.url }, can),
          can('webhooks.manage') && {
            label: 'Delete',
            icon: Trash2Icon,
            destructive: true,
            dialog: (control) => (
              <PreviewConfirmDialog
                control={control}
                action="delete_webhook_subscription"
                input={{ subscriptionId: webhook.id }}
                title="Delete webhook"
                done="Webhook deleted"
                destructive
              />
            ),
          },
        ]}
      />
    </div>
  )
}

/** Webhook subscriptions: where the app sends its events. */
export default function WebhooksPage() {
  usePageTitle('Webhooks')
  const can = useCan()
  // Only here, never in a query cache: the server does not return it again.
  const [secret, setSecret] = useState<string | null>(null)
  const webhooks = useQuery(webhookList({}))
  // In the header, and in the list while it is empty.
  const newWebhook = can('webhooks.manage') && (
    <DialogButton dialog={(control) => <WebhookCreateDialog control={control} onCreated={setSecret} />}>New webhook</DialogButton>
  )

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Webhooks" actions={newWebhook} />
      <WebhookSecretDialog secret={secret} onClose={() => setSecret(null)} />
      <QueryView query={webhooks} skeleton={<ListSkeleton columns={columns} />}>
        {(rows) => (
          <ListView
            id="webhooks"
            changesOf={changesOf}
            noun="webhooks"
            searchLabel="Search webhooks"
            columns={columns}
            rows={rows}
            searchIn={searchIn}
            // A URL's path or query can hold the receiver's credentials.
            privateSearch
            empty={
              <EmptyState
                icon={WebhookIcon}
                title="No webhooks yet"
                description="A webhook sends the app's events to another system as they happen."
                action={newWebhook}
              />
            }
          />
        )}
      </QueryView>
    </div>
  )
}
