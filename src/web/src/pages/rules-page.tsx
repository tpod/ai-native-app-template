import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { ProblemAlert } from '@/components/problem-alert'
import { RuleSources } from '@/components/rule-sources'
import { Badge } from '@/components/ui/badge'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { channelLabel, sentence } from '@/lib/labels'

type Rule = QueryResult<'list_rules'>[number]

const day = (iso: string) => new Date(iso).toLocaleDateString(undefined, { dateStyle: 'medium' })

const times = (count: number) => (count === 1 ? '1 time' : `${count} times`)

const refused = (rule: Rule) => rule.refusals.reduce((sum, r) => sum + Number(r.count), 0)

const hits = (rule: Rule) => refused(rule) + Number(rule.overrides)

const columns: DataTableColumn<Rule>[] = [
  {
    accessorKey: 'statement',
    header: 'Rule',
    cell: ({ row: { original: rule } }) => (
      <div className="flex min-w-60 flex-col gap-2 whitespace-normal">
        <p className="font-medium">{rule.statement}</p>
        {/* Nearly every rule is in force, so only the exception is worth a mark. */}
        {!rule.inForce && <Badge variant="secondary">Not in force</Badge>}
        <details className="text-xs">
          <summary className="w-fit cursor-pointer text-muted-foreground hover:text-foreground">Details</summary>
          <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
            <dt className="text-muted-foreground">Owner</dt>
            <dd>{rule.owner}</dd>
            <dt className="text-muted-foreground">Valid from</dt>
            <dd>{day(rule.validFrom)}</dd>
            {rule.validTo && (
              <>
                <dt className="text-muted-foreground">Valid to</dt>
                <dd>{day(rule.validTo)}</dd>
              </>
            )}
            <dt className="text-muted-foreground">Id</dt>
            <dd className="font-mono break-all">{rule.id}</dd>
          </dl>
        </details>
      </div>
    ),
  },
  {
    id: 'actions',
    header: 'Applies to',
    accessorFn: (rule) => rule.actions.map(sentence).join(', '),
    cell: ({ row: { original: rule } }) => (
      <ul>
        {rule.actions.map((action) => (
          <li key={action}>{sentence(action)}</li>
        ))}
      </ul>
    ),
  },
  {
    accessorKey: 'strength',
    header: 'If broken',
    cell: ({ row: { original: rule } }) =>
      rule.strength === 'hard' ? <Badge variant="destructive">Blocked</Badge> : <Badge variant="outline">Needs a reason</Badge>,
  },
  {
    id: 'sources',
    header: 'Source',
    enableSorting: false,
    cell: ({ row: { original: rule } }) => (
      <div className="min-w-48 whitespace-normal">
        <RuleSources sources={rule.sources} />
      </div>
    ),
  },
  {
    id: 'counts',
    header: 'Last 30 days',
    accessorFn: hits,
    cell: ({ row: { original: rule } }) => (
      <div className="flex flex-col gap-2">
        {hits(rule) === 0 && <p className="text-muted-foreground">None</p>}
        {refused(rule) > 0 && (
          <div>
            <p>Stopped {times(refused(rule))}</p>
            {rule.refusals.map((r) => (
              <p key={`${r.action}-${r.channel}`} className="text-xs text-muted-foreground">
                {rule.actions.length > 1 && `${sentence(r.action)}, `}
                {channelLabel(r.channel)}: {r.count}
              </p>
            ))}
          </div>
        )}
        {Number(rule.overrides) > 0 && <p>Overridden {times(Number(rule.overrides))}</p>}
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
    <div className="flex flex-col gap-4">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold">Business rules</h1>
        <p className="text-sm text-muted-foreground">
          What the app enforces, and who decided it. Trying the same thing twice counts twice.
        </p>
      </div>
      <Label htmlFor="rule-search" className="sr-only">
        Search rules
      </Label>
      <Input
        id="rule-search"
        type="search"
        className="max-w-sm"
        value={search}
        placeholder="Search rule, owner or source"
        onChange={(e) => setSearch(e.target.value)}
      />
      {error ? (
        <p className="text-destructive">{error.message}</p>
      ) : isPending ? (
        <p className="text-muted-foreground">Loading…</p>
      ) : 'problem' in data ? (
        <ProblemAlert problem={data.problem} />
      ) : (
        <div className="[&_td]:py-4 [&_td]:align-top">
          <DataTable columns={columns} data={data.data} emptyText={search ? 'No rule matches.' : 'No business rules yet.'} />
        </div>
      )}
    </div>
  )
}
