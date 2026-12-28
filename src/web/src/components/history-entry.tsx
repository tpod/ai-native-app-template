import type { ReactNode } from 'react'
import { Copy } from 'lucide-react'
import { toast } from 'sonner'
import type { QueryResult } from '@/api/actions'
import { Hint } from '@/components/hint'
import { RelativeTime } from '@/components/relative-time'
import { DetailRow, TechnicalDetails } from '@/components/technical-details'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { formatMoment } from '@/lib/app-time'
import type { OpenChain } from '@/lib/chain'
import { eventLabel } from '@/lib/event-label'
import { actorText, channelLabel, sentence } from '@/lib/labels'
import { textInWords } from '@/lib/readable-changes'
import { purposeText } from '@/lib/schedule-labels'

type Entry = QueryResult<'get_history'>[number]

function payloadEntries(payload: Entry['payload']): [string, string][] {
  if (typeof payload !== 'object' || payload === null) return []
  return Object.entries(payload as Record<string, unknown>).map(([k, v]) => [k, typeof v === 'string' ? textInWords(v) : JSON.stringify(v)])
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
  const actor = actorText(entry.userName, entry.agentName)
  return (
    <span className="text-xs text-muted-foreground">
      {/* No name: the system, which the channel says, or a change from before the app had users. */}
      {actor && `${actor} · `}
      {channelLabel(entry.channel)}
      {entry.client && ` (${entry.client})`}
      {/* Whose change started the chain: not who approved this one. */}
      {entry.setOffBy && ` · set off by ${actorText(entry.setOffBy.userName, entry.setOffBy.agentName) ?? 'a user'}`} ·{' '}
      <RelativeTime iso={entry.occurredAt} />
    </span>
  )
}

const STATED = ' (stated by the app)'

/**
 * Why the change happened, in words. Null for a change a person or agent asked for, which `MadeBy` already says, and
 * for one from before causes were recorded.
 */
function causeText(entry: Entry) {
  const { cause, causedBy } = entry
  if (!cause || cause.kind === 'request') return null
  const stated = cause.basis === 'stated' ? STATED : ''
  if (cause.kind === 'event') {
    if (!causedBy || causedBy.hidden || !causedBy.eventType) return "A change you don't have access to"
    return `Event: ${eventLabel(causedBy.eventType)}`
  }
  if (cause.kind === 'schedule' && cause.name) return `Planned: ${purposeText(cause.name)}${cause.dueAt ? `, due ${formatMoment(cause.dueAt)}` : ''}${stated}`
  if (cause.kind === 'job') return `Job: ${cause.name}${stated}`
  if (cause.kind === 'external') return `From ${cause.name}${stated}`
  return `${sentence(cause.kind)}${stated}`
}

function stepText({ process, version, step }: NonNullable<Entry['step']>) {
  return `${process} v${version}, step "${step}"${STATED}`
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
export function HistoryEntry({
  entry,
  record,
  onShowChain,
}: {
  entry: Entry
  record?: ReactNode
  /** Shows "Show chain" on a change whose chain holds more than itself. */
  onShowChain?: (chain: OpenChain) => void
}) {
  const label = eventLabel(entry.eventType)
  const { correlationId, executionId } = entry
  // A chain of this one change, in which nothing is planned, still working or failed, would show only this entry again.
  const chained = Number(entry.chainChanges) > 1 || Number(entry.chainUnfinished) > 0

  return (
    <li className="flex flex-col gap-3 rounded-lg border p-4 text-sm">
      <div className="flex flex-col gap-0.5">
        <span className="text-base font-medium">{label}</span>
        {record}
        <MadeBy entry={entry} />
      </div>
      <HistoryDetails entry={entry}>
        {onShowChain && correlationId && chained && (
          <Button
            variant="link"
            className="h-auto w-fit p-0"
            aria-label={`Show chain of ${label}`}
            onClick={() => onShowChain({ correlationId, executionId })}
          >
            Show chain
          </Button>
        )}
      </HistoryDetails>
    </li>
  )
}

/**
 * What an entry says besides its event and who made it: values, cause, reason, settings, overridden rules, and the
 * technical details last. Its parent spaces the parts.
 */
export function HistoryDetails({ entry, children }: { entry: Entry; children?: ReactNode }) {
  const payload = payloadEntries(entry.payload)
  const values = payload.filter(([key]) => !isId(key))
  const ids = payload.filter(([key]) => isId(key))
  const overridden = entry.overriddenRules.length > 0
  const cause = causeText(entry)
  const reason = entry.reason && !overridden

  return (
    <>
      {(values.length > 0 || reason || cause || entry.step || entry.settingsUsed.length > 0) && (
        <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1">
          {values.map(([key, value]) => (
            <DetailRow key={key} label={sentence(key)}>
              {value}
            </DetailRow>
          ))}
          {cause && <DetailRow label="Cause">{cause}</DetailRow>}
          {entry.step && <DetailRow label="Step">{stepText(entry.step)}</DetailRow>}
          {reason && <DetailRow label="Reason">{entry.reason} (given by the caller)</DetailRow>}
          {entry.settingsUsed.length > 0 && (
            <DetailRow label="Settings used">
              {entry.settingsUsed.map((s) => (
                <span key={s.name} className="block">
                  {s.name}: {s.value} {s.unit}
                </span>
              ))}
            </DetailRow>
          )}
        </dl>
      )}

      {children}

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
        <DetailRow label="cause">
          {entry.cause
            ? [entry.cause.kind, entry.cause.basis, entry.cause.name, entry.cause.reference].filter(Boolean).join(' · ')
            : 'Cause not recorded'}
        </DetailRow>
        {entry.causationId !== null && <DetailRow label="caused by">{entry.causationId}</DetailRow>}
        {entry.correlationId && <DetailRow label="chain">{entry.correlationId}</DetailRow>}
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
    </>
  )
}
