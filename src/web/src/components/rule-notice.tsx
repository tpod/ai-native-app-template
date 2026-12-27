import type { components } from '@/api/schema'
import { RuleSources } from '@/components/rule-sources'
import { formatMoment } from '@/lib/app-time'

/** A broken business rule, as a rule error's `details.rules` and a preview warning's `rule` carry it. */
export type BrokenRule = components['schemas']['BrokenRule']

type Props = { rule: Pick<BrokenRule, 'id' | 'statement' | 'sources' | 'retryAfter'> & { message: string | null } }

/** One broken business rule: what it says, what breaks it now and where it comes from. */
export function RuleNotice({ rule }: Props) {
  return (
    <div className="space-y-1">
      <p className="font-medium">
        {rule.statement} <span className="font-mono text-xs font-normal text-muted-foreground">{rule.id}</span>
      </p>
      <p>{rule.message}</p>
      {rule.retryAfter && <p>Possible again after {formatMoment(rule.retryAfter)}.</p>}
      <RuleSources sources={rule.sources} />
    </div>
  )
}
