import { UnplugIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import type { Agent } from '@/components/agent-form-dialog'
import type { DataTableColumn } from '@/components/data-table'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { RelativeTime } from '@/components/relative-time'
import { StatusBadge } from '@/components/status-badge'
import { describe } from '@/lib/agent-areas'
import { formatDate } from '@/lib/app-time'
import { historyItem } from '@/lib/history-item'

/** What the page of one's own agents and the one of everyone's share. */

export const nameColumn: DataTableColumn<Agent> = {
  accessorKey: 'name',
  header: 'Name',
  cell: ({ row: { original: agent } }) => (
    <span className="flex flex-wrap items-center gap-2 wrap-anywhere">
      {agent.name}
      {agent.status === 'ended' && <StatusBadge tone="neutral">Ended</StatusBadge>}
    </span>
  ),
}

export const detailColumns: DataTableColumn<Agent>[] = [
  {
    accessorKey: 'permissions',
    header: 'May do',
    enableSorting: false,
    cell: ({ row }) => (
      <ul>
        {describe(row.original.permissions).map((line) => (
          <li key={line}>{line}</li>
        ))}
      </ul>
    ),
  },
  {
    accessorKey: 'lastUsedAt',
    header: 'Last used',
    enableSorting: false,
    cell: ({ row: { original: agent } }) => (agent.lastUsedAt ? <RelativeTime iso={agent.lastUsedAt} /> : 'Never'),
  },
  { accessorKey: 'lastDay', header: 'Last day', cell: ({ row }) => formatDate(row.original.lastDay) },
]

/** The history of a connection is about its user, so it takes the permission to read users. */
export const agentHistoryItem = (agent: Agent, can: (permission: string) => boolean) =>
  can('users.read') && historyItem({ aggregateType: 'AgentConnection', aggregateId: agent.id, label: agent.name }, can)

/** @param owner Whose agent it is, when that is not the reader: two users may both have a "Laptop". */
export const disconnectItem = (agent: Agent, owner?: string): MenuItem => ({
  label: 'Disconnect',
  icon: UnplugIcon,
  destructive: true,
  dialog: (control) => (
    <PreviewConfirmDialog
      control={control}
      action="disconnect_agent_connection"
      input={{ connectionId: agent.id }}
      title={`Disconnect ${agent.name}${owner ? ` of ${owner}` : ''}`}
      done="Agent disconnected"
      destructive
    />
  ),
})
