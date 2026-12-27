import { Fragment, useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ScaleIcon } from 'lucide-react'
import { Link } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { ruleList } from '@/api/queries'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { ListView } from '@/components/list-view'
import { PageHeader } from '@/components/page-header'
import { QueryView } from '@/components/query-view'
import { RuleSources } from '@/components/rule-sources'
import { ListSkeleton } from '@/components/skeletons'
import { Badge } from '@/components/ui/badge'
import { usePageTitle } from '@/hooks/use-page-title'
import { sentence, sourceTypeLabels, topicFilter } from '@/lib/labels'
import type { ListFilter } from '@/lib/list-state'
import { withUnit } from '@/lib/setting-items'

type Rule = QueryResult<'list_rules'>[number]

const day = (iso: string) => new Date(iso).toLocaleDateString(undefined, { dateStyle: 'medium' })

const columns: DataTableColumn<Rule>[] = [
  {
    accessorKey: 'statement',
    header: 'Rule',
    cell: ({ row: { original: rule } }) => (
      <div className="flex min-w-60 flex-col gap-2 whitespace-normal">
        <div className="flex flex-col gap-1">
          <p className="font-medium">{rule.statement}</p>
          <span className="text-xs text-muted-foreground">{rule.topic.label}</span>
        </div>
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
            {rule.settings.map((setting) => (
              <Fragment key={setting.name}>
                <dt className="text-muted-foreground">
                  <Link className="font-mono underline underline-offset-4" to={`/settings?search=${encodeURIComponent(setting.name)}`}>
                    {setting.name}
                  </Link>
                </dt>
                <dd>{withUnit(setting.value, setting.unit)}</dd>
              </Fragment>
            ))}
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

const searchIn = (rule: Rule) => [rule.id, rule.statement, rule.owner, ...rule.sources.flatMap((s) => [s.reference, s.establishes])]

/** The filters after Topic, whose options depend on the rules. */
const filters: ListFilter<Rule>[] = [
  {
    id: 'strength',
    label: 'If broken',
    options: [
      { value: 'hard', label: 'Blocked' },
      { value: 'soft', label: 'Needs a reason' },
    ],
    valuesOf: (rule) => [rule.strength],
  },
  {
    id: 'source',
    label: 'Source',
    options: Object.entries(sourceTypeLabels).map(([value, label]) => ({ value, label })),
    // A law that is background only does not make the rule a legal one.
    valuesOf: (rule) => rule.sources.filter((s) => s.weight === 'binding').map((s) => s.type),
  },
  {
    id: 'concernsMe',
    label: 'Concerns me',
    options: [
      { value: 'yes', label: 'Concerns me' },
      { value: 'no', label: 'Does not' },
    ],
    valuesOf: (rule) => [rule.concernsMe ? 'yes' : 'no'],
  },
  {
    id: 'inForce',
    label: 'In force',
    options: [
      { value: 'yes', label: 'In force' },
      { value: 'no', label: 'Not in force' },
    ],
    valuesOf: (rule) => [rule.inForce ? 'yes' : 'no'],
  },
]

/** The business rule catalogue: every rule in the code and where it comes from. */
export default function RulesPage() {
  usePageTitle('Business rules')
  // All of them: a catalogue is short, and searching here also finds a rule by its sources.
  const rules = useQuery(ruleList)

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Business rules" description="What the app enforces, and who decided it." />
      <QueryView query={rules} skeleton={<ListSkeleton columns={columns} />}>
        {(rows) => <RuleList rules={rows} />}
      </QueryView>
    </div>
  )
}

function RuleList({ rules }: { rules: Rule[] }) {
  const all = useMemo(() => [topicFilter(rules), ...filters], [rules])
  return (
    <div className="md:[&_td]:py-4 md:[&_td]:align-top">
      <ListView
        id="rules"
        noun="rules"
        searchLabel="Search rules"
        columns={columns}
        rows={rules}
        searchIn={searchIn}
        filters={all}
        empty={<EmptyState icon={ScaleIcon} title="No business rules yet" description="A rule appears here once the code declares it." />}
      />
    </div>
  )
}
