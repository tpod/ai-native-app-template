import { BotIcon } from 'lucide-react'
import type { QueryResult } from '@/api/actions'
import { allAgentList } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { PageHeader } from '@/components/page-header'
import { PagedListView } from '@/components/paged-list-view'
import { usePageTitle } from '@/hooks/use-page-title'
import { agentHistoryItem, detailColumns, disconnectItem, nameColumn } from '@/lib/agent-columns'
import type { PagedFilter, PagedSorts } from '@/lib/paged-list'
import { useCan } from '@/lib/session-context'

type OwnedAgent = QueryResult<'list_all_agent_connections'>['items'][number]

const columns = [
  nameColumn,
  { accessorKey: 'userName', header: 'User', enableSorting: false },
  ...detailColumns,
  { id: 'actions', header: '', enableSorting: false, cell: ({ row }) => <OwnedAgentActions agent={row.original} /> },
] as DataTableColumn<OwnedAgent>[]

const filters: PagedFilter<'list_all_agent_connections'>[] = []
const sorts: PagedSorts<'list_all_agent_connections'> = { name: 'name', lastDay: 'last_day' }

/** What an agent may do is for its user to say, so nobody else edits it. */
function OwnedAgentActions({ agent }: { agent: OwnedAgent }) {
  const can = useCan()
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${agent.name} of ${agent.userName}`}
        subject={{ type: 'AgentConnection', id: agent.id }}
        items={[agentHistoryItem(agent, can), can('users.manage') && can('agents.connect') && disconnectItem(agent, agent.userName)]}
      />
    </div>
  )
}

/** Everyone's AI agents, for administrators. */
export default function AllAgentsPage() {
  usePageTitle('Agents')

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Agents" />
      <PagedListView
        id="all-agents"
        noun="agents"
        searchLabel="Search agents"
        list={allAgentList}
        columns={columns}
        filters={filters}
        sorts={sorts}
        empty={<EmptyState icon={BotIcon} title="No agents yet" description="An agent appears here when a user connects it." />}
      />
    </div>
  )
}
