import { useMemo, useRef } from 'react'
import { keepPreviousData, useInfiniteQuery } from '@tanstack/react-query'
import { cn } from 'cn'
import { ActivityIcon } from 'lucide-react'
import { Link } from 'react-router'
import type { QueryResult } from '@/api/actions'
import { activityList, type ActivityInput } from '@/api/queries'
import { EmptyState } from '@/components/empty-state'
import { HistoryEntry } from '@/components/history-entry'
import { ListToolbar } from '@/components/list-toolbar'
import { QueryError } from '@/components/load-state'
import { NoMatch } from '@/components/no-match'
import { PageHeader } from '@/components/page-header'
import { PendingButton } from '@/components/pending-button'
import { QueryView } from '@/components/query-view'
import { DetailSkeleton } from '@/components/skeletons'
import { useListState } from '@/hooks/use-list-state'
import { usePageTitle } from '@/hooks/use-page-title'
import { useSettledState } from '@/hooks/use-settled-state'
import { useShownAt } from '@/hooks/use-shown-at'
import { isFiltered, MAX_SEARCH, type FilterChoice, type ListState } from '@/lib/list-state'
import { recordLabel, recordTypes } from '@/lib/records'
import { useSession } from '@/lib/session-context'
import { isFromStore } from '@/lib/stored-pages'

type Entry = QueryResult<'list_activity'>[number]

const madeBy: FilterChoice = {
  id: 'madeBy',
  label: 'Made by',
  options: [
    { value: 'person', label: 'A person' },
    { value: 'agent', label: 'An AI agent' },
    { value: 'system', label: 'The system' },
  ],
}

function toInput({ search, filters }: ListState): ActivityInput {
  return {
    madeBy: filters.madeBy as ActivityInput['madeBy'],
    aggregateType: filters.type,
    userName: search.trim() || undefined,
  }
}

/** Which record changed, with the way to it. */
function RecordName({ entry: { aggregateType, aggregateId, recordName } }: { entry: Entry }) {
  const path = recordTypes[aggregateType]?.path?.(aggregateId)
  return (
    <span className="wrap-anywhere">
      {recordLabel(aggregateType)}{' '}
      {recordName &&
        (path ? (
          <Link to={path} className="font-medium underline underline-offset-4">
            {recordName}
          </Link>
        ) : (
          <span className="font-medium">{recordName}</span>
        ))}
    </span>
  )
}

/** What people, agents and the system changed lately, over all records the user may read. */
export default function ActivityPage() {
  usePageTitle('Activity')
  const { permissions } = useSession().user
  const settings = useMemo(() => {
    const types = Object.entries(recordTypes).filter(([, { permission }]) => permissions.includes(permission))
    const type: FilterChoice = { id: 'type', label: 'Type', options: types.map(([value, { label }]) => ({ value, label })) }
    return { filters: [madeBy, type], sortable: [], paged: true }
  }, [permissions])
  const { state, set, reset } = useListState(settings)
  const settled = useSettledState(state)
  const query = useInfiniteQuery({ ...activityList(toInput(settled)), placeholderData: keepPreviousData })
  const shownAt = useShownAt(query)
  const search = useRef<HTMLInputElement>(null)
  const stale = settled !== state || query.isPlaceholderData
  const nextFailed = query.isFetchNextPageError

  const clear = () => {
    reset()
    search.current?.focus()
  }

  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Activity" description="What people, AI agents and the system changed, newest first." />
      <ListToolbar
        searchLabel="Search by person"
        maxSearch={MAX_SEARCH}
        state={state}
        set={set}
        reset={clear}
        filters={settings.filters}
        summary=""
        columns={[]}
        hidden={[]}
        onHidden={() => {}}
        searchRef={search}
      />
      <QueryView
        query={{ data: query.data, dataUpdatedAt: shownAt, error: nextFailed ? null : query.error, refetch: query.refetch }}
        skeleton={<DetailSkeleton />}
      >
        {({ pages }) => {
          const entries = pages.flat()
          if (entries.length === 0)
            return isFiltered(settled) ? (
              <NoMatch noun="changes" onClear={clear} />
            ) : (
              <EmptyState icon={ActivityIcon} title="No changes yet" description="Every change to a record appears here." />
            )
          return (
            <div className="flex flex-col items-start gap-4">
              <ol aria-label="Changes" aria-busy={stale} className={cn('flex w-full flex-col gap-3', stale && 'opacity-60')}>
                {entries.map((entry) => (
                  <HistoryEntry key={entry.change.id} entry={entry.change} record={<RecordName entry={entry} />} />
                ))}
              </ol>
              {nextFailed && query.error && <QueryError error={query.error} onRetry={query.fetchNextPage} />}
              {/* Not on entries from the last visit: it would stop the request for the newest ones, and keep these as if they were. */}
              {query.hasNextPage && !nextFailed && !isFromStore(shownAt) && (
                <PendingButton variant="outline" pending={query.isFetchingNextPage} onClick={() => void query.fetchNextPage()}>
                  Load more
                </PendingButton>
              )}
            </div>
          )
        }}
      </QueryView>
    </div>
  )
}
