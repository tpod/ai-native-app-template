import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { useSearchParams } from 'react-router'
import { runQuery, type QueryResult } from '@/api/actions'
import { DataTable, type DataTableColumn } from '@/components/data-table'
import { LoadError, Loading } from '@/components/load-state'
import { ProblemAlert } from '@/components/problem-alert'
import { RuleSources } from '@/components/rule-sources'
import { Badge } from '@/components/ui/badge'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { useDebouncedValue } from '@/hooks/use-debounced-value'
import { usePageTitle } from '@/hooks/use-page-title'
import { sentence } from '@/lib/labels'

type Rule = QueryResult<'list_rules'>[number]

const day = (iso: string) => new Date(iso).toLocaleDateString(undefined, { dateStyle: 'medium' })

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
]

/** The business rule catalogue: every rule in the code and where it comes from. */
export default function RulesPage() {
  usePageTitle('Business rules')
  // In the URL, so going back to the list, reloading it and sharing it keep the search.
  const [params, setParams] = useSearchParams()
  const typed = params.get('search') ?? ''
  const search = useDebouncedValue(typed)
  const { data, error, refetch, isPlaceholderData } = useQuery({
    queryKey: ['rule-catalogue', search],
    queryFn: () => runQuery('list_rules', { search }),
    placeholderData: keepPreviousData,
  })

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-col gap-1">
        <h1 className="text-2xl font-semibold">Business rules</h1>
        <p className="text-sm text-muted-foreground">
          What the app enforces, and who decided it.
        </p>
      </div>
      <Label htmlFor="rule-search" className="sr-only">
        Search rules
      </Label>
      <Input
        id="rule-search"
        type="search"
        className="max-w-sm"
        value={typed}
        placeholder="Search rule, owner or source"
        onChange={(e) => setParams(e.target.value ? { search: e.target.value } : {}, { replace: true })}
      />
      {error && <LoadError error={error} onRetry={refetch} />}
      {!data ? (
        !error && <Loading />
      ) : 'problem' in data ? (
        <ProblemAlert problem={data.problem} />
      ) : (
        <div className="md:[&_td]:py-4 md:[&_td]:align-top">
          <DataTable
            columns={columns}
            data={data.data}
            emptyText={search ? 'No rule matches.' : 'No business rules yet.'}
            stale={isPlaceholderData}
          />
        </div>
      )}
    </div>
  )
}
