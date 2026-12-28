import { infiniteQueryOptions, queryOptions, type QueryKey } from '@tanstack/react-query'
import { readAgainIn } from '@/lib/chain'
import { refetchInterval } from '@/lib/freshness'
import type { PagedQueryName, PagedRow, PageInput } from '@/lib/paged-list'
import type { AnyQuery } from '@/lib/prefetch'
import type { QueryInput, QueryName, QueryResult } from './actions'
import { toLoadedPage, type LoadedPage, type PageAnswer } from './loaded-page'
import { readQuery } from './problem-error'

/**
 * Every query whose answer is cached. A page takes its query from here, so that what is loaded ahead or refetched after
 * a change is the same as what the page shows. Previews and the session have keys of their own.
 */

export type CacheMeta = {
  /** Aggregate types besides the key's own whose changes make this query stale. Without them it shows old data. */
  alsoShows?: readonly string[]
  /** It shows records of any type, so every change makes it stale. */
  showsAll?: boolean
  /** Opening it counts as viewed, so it is kept up to date for a while after it is left. */
  viewed?: boolean
  /** What was opened is kept on this computer, encrypted. Defaults to `viewed`. False for data too sensitive for that. */
  stored?: boolean
}

declare module '@tanstack/react-query' {
  interface Register {
    queryMeta: CacheMeta
  }
}

/** `type` is the aggregate type as the change stream names it. */
export const keys = {
  list: (type: string, name: QueryName, input: unknown) => [type, 'list', name, input] as const,
  item: (type: string, id: string, name: QueryName) => [type, 'item', id, name] as const,
  /** Data of no aggregate. It changes with a new version of the app only. */
  app: (name: QueryName, input: unknown = {}) => ['app', name, input] as const,
}

/** Whether what the user opened is kept on this computer. */
export const isStored = (meta: CacheMeta | undefined) => meta?.stored ?? meta?.viewed ?? false

/** How to make a query again from its key, by the name of the query. Every definition below adds itself. */
const definitions = new Map<unknown, (queryKey: QueryKey) => AnyQuery>()

/** The query that has this key, from its definition. Undefined for a key no definition makes. */
export function optionsFor(queryKey: QueryKey): AnyQuery | undefined {
  const name = queryKey[0] === 'app' ? queryKey[1] : queryKey[1] === 'item' ? queryKey[3] : queryKey[2]
  return definitions.get(name)?.(queryKey)
}

type Options = Pick<CacheMeta, 'alsoShows' | 'showsAll' | 'stored'>

/** A list that is loaded in full. */
export function defineList<N extends QueryName>(type: string, name: N, options: Options = {}) {
  const list = (input: QueryInput<N>) =>
    queryOptions({
      queryKey: keys.list(type, name, input),
      queryFn: () => readQuery(name, input),
      meta: { ...options, viewed: true },
    })
  definitions.set(name, (key) => list(key[3] as QueryInput<N>))
  return list
}

export type PagedListDefinition<N extends PagedQueryName> = ReturnType<typeof definePagedList<N>>

/**
 * A list that the server searches, filters, sorts and pages. `within` names the fields that a page fixes, such as the
 * building whose homes it lists: they are not a filter the user could clear. `defaults` is what it asks for where the user
 * chose nothing, such as only what is still open: the list then has to say so, because it leaves rows out. `neverFresh` is
 * for a list with something that changes without a hint: it is read again each time it is opened.
 */
export function definePagedList<N extends PagedQueryName>(
  type: string,
  name: N,
  {
    within = [],
    defaults,
    neverFresh = false,
    ...options
  }: Options & { within?: readonly (keyof QueryInput<N> & string)[]; defaults?: Partial<QueryInput<N>>; neverFresh?: boolean } = {},
) {
  const page = (input: PageInput) =>
    queryOptions({
      queryKey: keys.list(type, name, input),
      queryFn: async (): Promise<LoadedPage<PagedRow<N>>> => {
        // The types of a list's filters and sorts already hold the query's own names and values.
        const answer = await readQuery(name, { ...defaults, ...input } as unknown as QueryInput<N>)
        return toLoadedPage(answer as PageAnswer<PagedRow<N>>, input, within)
      },
      meta: { ...options, viewed: true },
      // Left out otherwise: an undefined one would replace the default.
      ...(neverFresh && { staleTime: 0 }),
    })
  definitions.set(name, (key) => page(key[3] as PageInput))
  return { type, name, page }
}

export type RecordDefinition<T> = ReturnType<typeof defineRecord<T>>

/** One record, by its id. */
export function defineRecord<T>(type: string, name: QueryName, read: (id: string) => Promise<T>, options: Options = {}) {
  const query = (id: string) =>
    queryOptions({
      queryKey: keys.item(type, id, name),
      queryFn: () => read(id),
      meta: { ...options, viewed: true },
    })
  definitions.set(name, (key) => query(key[2] as string))
  return { type, query }
}

/** A record that can also be read together with others: the definition of the record, plus `readMany`. */
export type BatchRecordDefinition<T extends { id: string }> = RecordDefinition<T> & {
  /** Leaves out what does not exist or the user may not see. */
  readMany: (ids: string[]) => Promise<T[]>
}

export const userList = definePagedList('User', 'list_users')
export const webhookList = defineList('WebhookSubscription', 'list_webhook_subscriptions')
// The name of the user who changed a setting last is read with it, and a user's name never changes.
export const settingList = defineList('SettingRecord', 'list_settings')

/**
 * The settings with the values of one record, such as a building's own limit. A record's page reads it beside the record,
 * so it does not count as a list the user opened: a few records would push out the real ones.
 */
export const settingsOf = (level: string, scopeId: string) => ({ ...settingList({ level, scopeId }), meta: { viewed: false } })

// The last use and the end of an agent come without a hint, and only who may read users gets one for the rest.
export const agentList = definePagedList('AgentConnection', 'list_agent_connections', { neverFresh: true })
export const allAgentList = definePagedList('AgentConnection', 'list_all_agent_connections', { alsoShows: ['User'], neverFresh: true })

/** What the user can allow an agent. It follows their roles, so it is never fresh. */
export const agentPermissions = queryOptions({
  queryKey: keys.app('list_agent_permissions'),
  queryFn: () => readQuery('list_agent_permissions', {}),
  staleTime: 0,
})

export const ruleList = queryOptions({
  queryKey: keys.app('list_rules'),
  queryFn: () => readQuery('list_rules', {}),
  meta: { stored: true },
})
definitions.set('list_rules', () => ruleList)

/**
 * The actions planned for a later time, of records of any type. Without a choice of states it shows what is still open.
 * A run is no aggregate: every change of one is a change of its record.
 */
export const scheduledRuns = definePagedList('schedule', 'list_scheduled_runs', {
  showsAll: true,
  within: ['subjectType', 'subjectId'],
  defaults: { state: ['planned', 'paused', 'needs_attention'] },
})

/** What is still planned for one record. Its page reads it beside the record, so it does not count as a list the user opened. */
export const scheduledRunsOf = (subjectType: string, subjectId: string) => ({
  ...scheduledRuns.page({ page: 1, pageSize: 25, includeCounts: true, subjectType, subjectId }),
  meta: { showsAll: true, viewed: false },
})

/** Whether one record is paused, and whether the user may pause it. A pause is a change of the record. */
export const scheduleStatus = (type: string, id: string) =>
  queryOptions({
    queryKey: keys.item(type, id, 'get_schedule_status'),
    queryFn: () => readQuery('get_schedule_status', { subjectType: type, subjectId: id }),
  })

/**
 * The groups of planned runs with their limits. A run also starts and becomes late without a change of any record, so the
 * page that shows them reads them again now and then.
 */
export const scheduleGroups = queryOptions({
  queryKey: keys.list('schedule', 'list_schedule_groups', {}),
  queryFn: () => readQuery('list_schedule_groups', {}),
  meta: { showsAll: true },
})

export const webhookEvents = queryOptions({ queryKey: keys.app('list_webhook_events'), queryFn: () => readQuery('list_webhook_events', {}) })

/** The business rules that stand in the way of each action on a record now. Time alone can change that, so it is never fresh. */
export const rulesNow = (type: string, id: string) =>
  queryOptions({
    queryKey: keys.item(type, id, 'check_rules'),
    queryFn: () => readQuery('check_rules', { aggregateType: type, aggregateId: id }),
    staleTime: 0,
  })

/** The newest deliveries shown; there is no paging. */
const DELIVERIES = 50

/** Deliveries are not in the change stream, so they are never fresh, and the panel that shows them polls. */
export const webhookDeliveries = (id: string) =>
  queryOptions({
    queryKey: keys.item('WebhookSubscription', id, 'list_outbox_deliveries'),
    queryFn: () => readQuery('list_outbox_deliveries', { subscriber: `webhook:${id}`, limit: DELIVERIES }),
    staleTime: 0,
  })

export type HistoryItem = QueryResult<'get_history'>[number]

/** The page size asked of get_history. */
export const HISTORY_PAGE = 50

/** The history of one aggregate in pages, newest first. It names the users who made the changes, and their agents. */
export const historyOf = (type: string, id: string) =>
  infiniteQueryOptions({
    queryKey: keys.item(type, id, 'get_history'),
    queryFn: ({ pageParam }) =>
      readQuery('get_history', { aggregateType: type, aggregateId: id, newestFirst: true, beforeId: pageParam, limit: HISTORY_PAGE }),
    // int64 ids arrive typed as string | number from the OpenAPI schema; they are passed back unchanged.
    initialPageParam: undefined as HistoryItem['id'] | undefined,
    getNextPageParam: (last) => (last.length === HISTORY_PAGE ? last[last.length - 1].id : undefined),
    meta: { alsoShows: ['User', 'AgentConnection'] },
  })

export type ChainChange = QueryResult<'get_history_chain'>['changes'][number]
export type ChainStatus = NonNullable<QueryResult<'get_history_chain'>['status']>

/**
 * Every change of one chain, across records, oldest first in pages. Any change can join a chain, so any refetches it.
 * It is also read again while a handler works or a run is due: one that finishes without a change raises no event, so
 * nothing else would say that the chain is over.
 */
export const chainOf = (correlationId: string) =>
  infiniteQueryOptions({
    queryKey: keys.list('chain', 'get_history_chain', { correlationId }),
    queryFn: ({ pageParam }) => readQuery('get_history_chain', { correlationId, afterId: pageParam, limit: HISTORY_PAGE }),
    initialPageParam: undefined as ChainChange['id'] | undefined,
    getNextPageParam: ({ changes }) => (changes.length === HISTORY_PAGE ? changes[changes.length - 1].id : undefined),
    refetchInterval: ({ queryKey, state }) => {
      const pages = state.data?.pages ?? []
      const status = pages.at(-1)?.status ?? null
      return readAgainIn(status, pages.flatMap(({ changes }) => changes), Date.now()) || refetchInterval({ queryKey })
    },
    meta: { showsAll: true },
  })

export type ActivityInput = Omit<QueryInput<'list_activity'>, 'beforeId' | 'limit'>

/**
 * The newest changes of every record the user may read, in pages. Not in `definitions`: only its page can refetch an
 * infinite query, because without one the query is read as a single page.
 */
export const activityList = (input: ActivityInput) =>
  infiniteQueryOptions({
    queryKey: keys.list('activity', 'list_activity', input),
    queryFn: ({ pageParam }) => readQuery('list_activity', { ...input, beforeId: pageParam, limit: HISTORY_PAGE }),
    initialPageParam: undefined as HistoryItem['id'] | undefined,
    getNextPageParam: (last) => (last.length === HISTORY_PAGE ? last[last.length - 1].change.id : undefined),
    meta: { showsAll: true, stored: true },
  })

/** Who changed the records of one type lately, or of any type. Read when a row on screen has just changed. */
export const latestChangesOf = (type?: string) =>
  queryOptions({
    queryKey: keys.list('activity', 'list_activity', { latest: type ?? '*' }),
    queryFn: () => readQuery('list_activity', { aggregateType: type ? [type] : undefined, limit: HISTORY_PAGE }),
    meta: { showsAll: true },
  })
