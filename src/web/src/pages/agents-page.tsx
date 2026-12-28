import { useState } from 'react'
import { BotIcon, SlidersHorizontalIcon } from 'lucide-react'
import { agentList } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import { ConnectAgentDialog, EditAgentDialog, type Agent } from '@/components/agent-form-dialog'
import { AgentTokenDialog, type NewAgent } from '@/components/agent-token-dialog'
import type { DataTableColumn } from '@/components/data-table'
import { DialogButton } from '@/components/dialog-button'
import { EmptyState } from '@/components/empty-state'
import { PageHeader } from '@/components/page-header'
import { PagedListView } from '@/components/paged-list-view'
import { usePageTitle } from '@/hooks/use-page-title'
import { agentHistoryItem, detailColumns, disconnectItem, nameColumn } from '@/lib/agent-columns'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'
import { useCan } from '@/lib/session-context'

const columns: DataTableColumn<Agent>[] = [
  nameColumn,
  ...detailColumns,
  { id: 'actions', header: '', enableSorting: false, cell: ({ row }) => <AgentActions agent={row.original} /> },
]

const filters: PagedFilter<'list_agent_connections'>[] = []
const sorts: PagedSorts<'list_agent_connections'> = { name: 'name', lastDay: 'last_day' }

function AgentActions({ agent }: { agent: Agent }) {
  const can = useCan()
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${agent.name}`}
        subject={{ type: 'AgentConnection', id: agent.id }}
        items={[
          {
            label: 'Edit',
            icon: SlidersHorizontalIcon,
            blocked: agent.status === 'ended' && 'Its last day has passed. Connect it again.',
            dialog: (control) => <EditAgentDialog agent={agent} control={control} />,
          },
          agentHistoryItem(agent, can),
          disconnectItem(agent),
        ]}
      />
    </div>
  )
}

/** The AI agents that work for the signed-in user, and what each may do. */
export default function AgentsPage() {
  usePageTitle('My agents')
  // Only here, never in a query cache: the server does not return the token again.
  const [connected, setConnected] = useState<NewAgent | null>(null)
  // In the header, and in the list while it is empty.
  const connect = (
    <DialogButton dialog={(control) => <ConnectAgentDialog control={control} onConnected={setConnected} />}>Connect agent</DialogButton>
  )

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="My agents" actions={connect} />
      <AgentTokenDialog agent={connected} onClose={() => setConnected(null)} />
      <PagedListView
        id="agents"
        noun="agents"
        searchLabel="Search agents"
        list={agentList}
        columns={columns}
        filters={filters}
        sorts={sorts}
        empty={
          <EmptyState
            icon={BotIcon}
            title="No agents yet"
            description="Connect Claude Code, Codex or another AI agent, and choose what it may do for you."
            action={connect}
          />
        }
      />
    </div>
  )
}
