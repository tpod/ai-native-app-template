import type { ReactNode } from 'react'
import { Copy } from 'lucide-react'
import { toast } from 'sonner'
import type { QueryResult } from '@/api/actions'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip'
import { channelLabel, sentence } from '@/lib/labels'
import { relativeTime } from '@/lib/relative-time'

type Entry = QueryResult<'get_history'>[number]

/** `project.task_added` → `Task added`: the panel already says which aggregate this is. */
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

function Row({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="contents">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="min-w-0 break-words">{children}</dd>
    </div>
  )
}

/** One committed event: what happened and who did it first, then any overridden rule, with ids and trace folded away. */
export function HistoryEntry({ entry }: { entry: Entry }) {
  const payload = payloadEntries(entry.payload)
  const values = payload.filter(([key]) => !isId(key))
  const ids = payload.filter(([key]) => isId(key))
  const overridden = entry.overriddenRules.length > 0

  return (
    <li className="flex flex-col gap-3 rounded-lg border p-4 text-sm">
      <div className="flex flex-col gap-0.5">
        <span className="text-base font-medium">{eventLabel(entry.eventType)}</span>
        <span className="text-xs text-muted-foreground">
          {/* No name: the system, which the channel says, or a change from before the app had users. */}
          {entry.userName && `${entry.userName} · `}
          {channelLabel(entry.channel)}
          {entry.client && ` (${entry.client})`} ·{' '}
          <Tooltip>
            <TooltipTrigger asChild>
              <time dateTime={entry.occurredAt}>{relativeTime(entry.occurredAt)}</time>
            </TooltipTrigger>
            <TooltipContent>{new Date(entry.occurredAt).toLocaleString()}</TooltipContent>
          </Tooltip>
        </span>
      </div>

      {(values.length > 0 || (entry.reason && !overridden)) && (
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
          {values.map(([key, value]) => (
            <Row key={key} label={sentence(key)}>
              {value}
            </Row>
          ))}
          {entry.reason && !overridden && <Row label="Reason">{entry.reason}</Row>}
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
            <Row label="Reason">{entry.reason}</Row>
          </dl>
        </div>
      )}

      <details className="text-xs">
        <summary className="w-fit cursor-pointer text-muted-foreground hover:text-foreground">Technical details</summary>
        <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 font-mono">
          <Row label="event">{entry.eventType}</Row>
          <Row label="action">{entry.action}</Row>
          {entry.overriddenRules.map((rule) => (
            <Row key={rule.id} label="rule">
              {rule.id}
            </Row>
          ))}
          {ids.map(([key, value]) => (
            <Row key={key} label={key}>
              {value}
            </Row>
          ))}
          {entry.traceId && (
            <Row label="trace">
              {entry.traceId}{' '}
              <Button
                variant="ghost"
                size="icon-xs"
                aria-label="Copy trace id"
                onClick={() => void copyTraceId(entry.traceId ?? '')}
              >
                <Copy />
              </Button>
            </Row>
          )}
        </dl>
      </details>
    </li>
  )
}
