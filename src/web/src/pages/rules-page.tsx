import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { ProblemAlert } from '@/components/problem-alert'
import { RuleSources } from '@/components/rule-sources'
import { Badge } from '@/components/ui/badge'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

type Rule = QueryResult<'list_rules'>[number]

const day = (iso: string) => new Date(iso).toLocaleDateString()

const refused = (rule: Rule) => rule.refusals.reduce((sum, r) => sum + Number(r.count), 0)

const columns: DataTableColumn<Rule>[] = [
  {
    accessorKey: 'statement',
    header: 'Rule',
    cell: ({ row: { original: rule } }) => (
      <div className="min-w-72 space-y-1 whitespace-normal">
        <p className="font-medium">{rule.statement}</p>
        <RuleSources sources={rule.sources} />
        <p className="text-xs text-muted-foreground">
          Owner: {rule.owner}. Guards: {rule.actions.join(', ')}. <span className="font-mono">{rule.id}</span>
        </p>
      </div>
    ),
  },
  {
    accessorKey: 'strength',
    header: 'Effect',
    cell: ({ row: { original: rule } }) =>
      rule.strength === 'hard' ? <Badge variant="destructive">Blocks</Badge> : <Badge variant="outline">Needs a reason</Badge>,
  },
  {
    accessorKey: 'validFrom',
    header: 'In force',
    cell: ({ row: { original: rule } }) => (
      <div>
        <p>{rule.inForce ? 'Yes' : 'No'}</p>
        <p className="text-xs text-muted-foreground">
          {day(rule.validFrom)} – {rule.validTo && day(rule.validTo)}
        </p>
      </div>
    ),
  },
  {
    id: 'counts',
    header: 'Last 30 days',
    accessorFn: refused,
    cell: ({ row: { original: rule } }) => (
      <div>
        <p>Refused: {refused(rule)}</p>
        {rule.refusals.map((r) => (
          <p key={`${r.action}-${r.channel}`} className="text-xs text-muted-foreground">
            {r.action} ({r.channel}): {r.count}
          </p>
        ))}
        {rule.strength === 'soft' && <p>Overridden: {rule.overrides}</p>}
      </div>
    ),
  },
]

/** The business rule catalogue: every rule in the code, where it comes from and how often it stopped someone. */
export default function RulesPage() {
  const [search, setSearch] = useState('')
  const { data, isPending, error } = useQuery({
    queryKey: ['rule-catalogue', search],
    queryFn: () => runQuery('list_rules', { search }),
    placeholderData: keepPreviousData,
  })

  return (
    <div className="space-y-4">
      <h1 className="text-2xl font-semibold">Business rules</h1>
      <p className="text-sm text-muted-foreground">
        Every attempt counts, also when the same person tries again, so the numbers are attempts and not cases.
      </p>
      <div className="max-w-sm space-y-1.5">
        <Label htmlFor="rule-search">Search</Label>
        <Input
          id="rule-search"
          type="search"
          value={search}
          placeholder="Rule, owner or source"
          onChange={(e) => setSearch(e.target.value)}
        />
      </div>
      {error ? (
        <p className="text-destructive">{error.message}</p>
      ) : isPending ? (
        <p className="text-muted-foreground">Loading…</p>
      ) : 'problem' in data ? (
        <ProblemAlert problem={data.problem} />
      ) : (
        <DataTable columns={columns} data={data.data} emptyText={search ? 'No rule matches.' : 'No business rules yet.'} />
      )}
    </div>
  )
}
