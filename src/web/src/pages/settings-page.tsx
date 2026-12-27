import { useMemo } from 'react'
import { useQuery } from '@tanstack/react-query'
import { SlidersHorizontalIcon } from 'lucide-react'
import { Link } from 'react-router'
import { settingList } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import type { DataTableColumn } from '@/components/data-table'
import { EmptyState } from '@/components/empty-state'
import { ListView } from '@/components/list-view'
import { PageHeader } from '@/components/page-header'
import { QueryView } from '@/components/query-view'
import { RelativeTime } from '@/components/relative-time'
import { ListSkeleton } from '@/components/skeletons'
import { StatusBadge } from '@/components/status-badge'
import { Badge } from '@/components/ui/badge'
import { usePageTitle } from '@/hooks/use-page-title'
import { formatDay } from '@/lib/app-time'
import { historyItem } from '@/lib/history-item'
import { topicFilter } from '@/lib/labels'
import type { ListFilter } from '@/lib/list-state'
import { useCan } from '@/lib/session-context'
import { changeSettingItem, withdrawItem, withUnit, type Setting } from '@/lib/setting-items'

type Bound = NonNullable<Setting['min']>
/** A setting is known by its name, which is permanent. */
type Row = Setting & { id: string }

/** One end of the range, with the rule that sets it or the reason for it. */
function RangeEnd({ label, bound, unit }: { label: string; bound: Bound | null; unit: string }) {
  if (!bound) return null
  return (
    <div>
      <span className="text-muted-foreground">{label} </span>
      {withUnit(bound.value, unit)}
      {bound.ruleId ? (
        <>
          {', set by '}
          <Link className="font-mono text-xs underline underline-offset-4" to={`/rules?search=${encodeURIComponent(bound.ruleId)}`}>
            {bound.ruleId}
          </Link>
        </>
      ) : (
        bound.reason && <p className="text-xs text-muted-foreground">{bound.reason}</p>
      )}
    </div>
  )
}

const columns: DataTableColumn<Row>[] = [
  {
    accessorKey: 'label',
    header: 'Setting',
    cell: ({ row: { original: setting } }) => (
      <div className="flex min-w-48 flex-col gap-1 whitespace-normal">
        <span className="font-medium">{setting.label}</span>
        <span className="font-mono text-xs text-muted-foreground">{setting.name}</span>
        <span className="text-xs text-muted-foreground">{setting.topic.label}</span>
      </div>
    ),
  },
  {
    id: 'value',
    header: 'Value in force',
    accessorFn: (setting) => setting.inForce.value,
    cell: ({ row: { original: setting } }) => (
      <div className="flex flex-col items-start gap-1">
        <span>{withUnit(setting.inForce.value, setting.unit)}</span>
        <div className="flex flex-wrap gap-1">
          <StatusBadge tone={setting.inForce.isDefault ? 'neutral' : 'success'}>
            {setting.inForce.isDefault ? 'default' : setting.inForce.level}
          </StatusBadge>
          {setting.inForce.clamped && <Badge variant="destructive">Clamped</Badge>}
        </div>
      </div>
    ),
  },
  {
    id: 'range',
    header: 'Range',
    enableSorting: false,
    cell: ({ row: { original: setting } }) => (
      <div className="flex min-w-48 flex-col gap-1 whitespace-normal">
        <RangeEnd label="From" bound={setting.min} unit={setting.unit} />
        <RangeEnd label="To" bound={setting.max} unit={setting.unit} />
      </div>
    ),
  },
  {
    id: 'next',
    header: 'Next change',
    accessorFn: (setting) => setting.upcoming[0]?.startsAt ?? '',
    cell: ({ row: { original: setting } }) => {
      const next = setting.upcoming[0]
      if (!next) return <span className="text-muted-foreground">None planned</span>
      return (
        <span>
          {next.value === null ? 'Standard value from' : `${withUnit(next.value, setting.unit)} from`}{' '}
          {next.startsAt && formatDay(next.startsAt)}
        </span>
      )
    },
  },
  {
    id: 'last',
    header: 'Last change',
    accessorFn: (setting) => setting.lastChange?.at ?? '',
    cell: ({ row: { original: setting } }) => {
      const last = setting.lastChange
      if (!last) return <span className="text-muted-foreground">Never</span>
      return (
        <div className="flex min-w-40 flex-col gap-1 whitespace-normal">
          <span>
            {last.userName ?? 'The system'}, <RelativeTime iso={last.at} />
          </span>
          {last.reason && <span className="text-xs text-muted-foreground">{last.reason}</span>}
        </div>
      )
    },
  },
  {
    id: 'actions',
    header: '',
    enableSorting: false,
    cell: ({ row }) => <RowActions setting={row.original} />,
  },
]

// A row is a setting, and its records are of several levels: the events name the setting.
const changesOf = { type: 'SettingRecord', idKey: 'name' }

const searchIn = (setting: Row) => [setting.label, setting.name, setting.description, setting.owner]

/** The page acts on the standard value, so that is the one it means. */
const canChange: ListFilter<Row> = {
  id: 'canChange',
  label: 'You can change',
  options: [
    { value: 'yes', label: 'You can change' },
    { value: 'no', label: 'Only others can' },
  ],
  valuesOf: (setting) => [setting.canChange.standard ? 'yes' : 'no'],
}

/**
 * The page acts on the standard value. A scope's own value, such as a project's, is changed and reset from the menu of
 * that record, where its name is known.
 */
function RowActions({ setting }: { setting: Setting }) {
  const can = useCan()
  const standard = setting.records.find((r) => r.level === 'standard')
  const change = setting.canChange.standard
  return (
    <div className="flex md:justify-end">
      <ActionMenu
        label={`Actions for ${setting.label}`}
        items={[
          change && changeSettingItem(setting, { current: setting.inForce.level === 'standard' ? setting.inForce.value : '' }),
          ...(change && standard ? setting.upcoming.map((entry) => withdrawItem(setting, standard.settingId, entry)) : []),
          !!standard && historyItem({ aggregateType: 'SettingRecord', aggregateId: standard.settingId, label: setting.label }, can),
        ]}
      />
    </div>
  )
}

/** Runtime settings: the business values that change while the app runs. */
export default function SettingsPage() {
  usePageTitle('Settings')
  const settings = useQuery(settingList({}))

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Settings" description="Business values that change while the app runs, and who decided them." />
      <QueryView query={settings} skeleton={<ListSkeleton columns={columns} />}>
        {(rows) => <SettingList settings={rows} />}
      </QueryView>
    </div>
  )
}

function SettingList({ settings }: { settings: Setting[] }) {
  const rows = useMemo(() => settings.map((setting): Row => ({ ...setting, id: setting.name })), [settings])
  const filters = useMemo(() => [topicFilter(rows), canChange], [rows])
  return (
    <div className="md:[&_td]:py-4 md:[&_td]:align-top">
      <ListView
        id="settings"
        changesOf={changesOf}
        noun="settings"
        searchLabel="Search settings"
        columns={columns}
        rows={rows}
        searchIn={searchIn}
        filters={filters}
        empty={<EmptyState icon={SlidersHorizontalIcon} title="No settings yet" description="A setting appears here once the code declares it." />}
      />
    </div>
  )
}
