import type { ReactNode } from 'react'
import { Copy } from 'lucide-react'
import { toast } from 'sonner'
import type { QueryResult } from '@/api/actions'
import { Hint } from '@/components/hint'
import { RelativeTime } from '@/components/relative-time'
import { DetailRow, TechnicalDetails } from '@/components/technical-details'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { channelLabel, sentence } from '@/lib/labels'

type Entry = QueryResult<'get_history'>[number]

/** `project.task_added` → `Task added`: what is around it already says which aggregate this is. */
function eventLabel(eventType: string) {
  return sentence(eventType.slice(eventType.indexOf('.') + 1))
}

function payloadEntries(payload: Entry['payload']): [string, string][] {
  if (typeof payload !== 'object' || payload === null) return []
  return Object.entries(payload as Record<string, unknown>).map(([k, v]) => [k, typeof v === 'string' ? v : JSON.stringify(v)])
}

function isId(key: string) {
  return key === 'id' || key.endsWith('Id')
}

async function copyTraceId(traceId: string) {
  try {
    // Undefined on plain http away from localhost; that throws and lands below.
    await navigator.clipboard.writeText(traceId)
    toast.success('Trace id copied')
  } catch {
    toast.error('The browser blocked copying. Select the trace id and copy it manually.')
  }
}

/** Who made a change, through what, and when. */
function MadeBy({ entry }: { entry: Entry }) {
  return (
    <span className="text-xs text-muted-foreground">
      {/* No name: the system, which the channel says, or a change from before the app had users. */}
      {entry.userName && `${entry.userName} · `}
      {channelLabel(entry.channel)}
      {entry.client && ` (${entry.client})`} · <RelativeTime iso={entry.occurredAt} />
    </span>
  )
}

/** One committed event in two or three lines, beside the record itself. */
export function HistoryLine({ entry }: { entry: Entry }) {
  const values = payloadEntries(entry.payload).filter(([key]) => !isId(key))
  return (
    <li className="flex flex-col gap-0.5 text-sm">
      <span className="font-medium">{eventLabel(entry.eventType)}</span>
      {values.length > 0 && <span className="line-clamp-2 wrap-anywhere">{values.map(([, value]) => value).join(', ')}</span>}
      <MadeBy entry={entry} />
    </li>
  )
}

/**
 * One committed event: what happened and who did it first, then any overridden rule, with ids and trace folded away.
 * `record` names what changed, where that is not clear.
 */
export function HistoryEntry({ entry, record }: { entry: Entry; record?: ReactNode }) {
  const payload = payloadEntries(entry.payload)
  const values = payload.filter(([key]) => !isId(key))
  const ids = payload.filter(([key]) => isId(key))
  const overridden = entry.overriddenRules.length > 0

  return (
    <li className="flex flex-col gap-3 rounded-lg border p-4 text-sm">
      <div className="flex flex-col gap-0.5">
        <span className="text-base font-medium">{eventLabel(entry.eventType)}</span>
        {record}
        <MadeBy entry={entry} />
      </div>

      {(values.length > 0 || (entry.reason && !overridden)) && (
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
          {values.map(([key, value]) => (
            <DetailRow key={key} label={sentence(key)}>
              {value}
            </DetailRow>
          ))}
          {entry.reason && !overridden && <DetailRow label="Reason">{entry.reason}</DetailRow>}
        </dl>
      )}

      {overridden && (
        <div className="flex flex-col gap-2 rounded-md bg-muted p-3">
          <Badge variant="destructive">Rule overridden</Badge>
          {entry.overriddenRules.map((rule) => (
            <div key={rule.id}>
              <p className="font-medium">{rule.statement}</p>
              <p className="text-muted-foreground">{rule.message}</p>
            </div>
          ))}
          <dl className="grid grid-cols-[auto_1fr] gap-x-4">
            <DetailRow label="Reason">{entry.reason}</DetailRow>
          </dl>
        </div>
      )}

      <TechnicalDetails>
        <DetailRow label="event">{entry.eventType}</DetailRow>
        <DetailRow label="action">{entry.action}</DetailRow>
        {entry.overriddenRules.map((rule) => (
          <DetailRow key={rule.id} label="rule">
            {rule.id}
          </DetailRow>
        ))}
        {ids.map(([key, value]) => (
          <DetailRow key={key} label={key}>
            {value}
          </DetailRow>
        ))}
        {entry.traceId && (
          <DetailRow label="trace">
            {entry.traceId}{' '}
            <Hint text="Copy trace id">
              <Button
                variant="ghost"
                size="icon-xs"
                aria-label="Copy trace id"
                onClick={() => void copyTraceId(entry.traceId ?? '')}
              >
                <Copy />
              </Button>
            </Hint>
          </DetailRow>
        )}
      </TechnicalDetails>
    </li>
  )
}
