import { useQuery } from '@tanstack/react-query'
import { webhookList } from '@/api/queries'
import { useCan } from '@/lib/session-context'

const listed = new Intl.ListFormat('en', { type: 'conjunction' })

/** The systems outside the app that are told: only their hosts, because the rest of a URL can hold credentials. */
export function AlsoNotifies({ ids }: { ids: string[] }) {
  const { data } = useQuery({ ...webhookList({}), enabled: useCan()('webhooks.read') })
  const hosts = new Set(data?.filter(({ id }) => ids.includes(id)).map(({ url }) => new URL(url).host))
  const named = hosts.size > 0 ? listed.format([...hosts]) : ids.length === 1 ? '1 webhook' : `${ids.length} webhooks`
  return <p className="text-muted-foreground">Also notifies {named}</p>
}
