import { useQuery } from '@tanstack/react-query'
import { runQuery } from '@/api/actions'
import { ProblemAlert } from '@/components/problem-alert'
import { RuleNotice } from '@/components/rule-notice'
import { Badge } from '@/components/ui/badge'
import { actionLabel } from '@/lib/action-label'

type Props = { aggregateType: string; aggregateId: string }

/**
 * The business rules that stand in the way for one aggregate right now, per action, from check_rules. Renders nothing
 * when no rule is broken. A rule that depends on what the user types shows up in the preview instead.
 */
export function RuleStatus({ aggregateType, aggregateId }: Props) {
  const { data } = useQuery({
    queryKey: ['rules', aggregateType, aggregateId],
    queryFn: () => runQuery('check_rules', { aggregateType, aggregateId }),
  })

  // The panel only informs: while it loads or fails, the preview still shows every rule.
  if (!data) return null
  if ('problem' in data) return <ProblemAlert problem={data.problem} />

  const affected = data.data.actions
    .map((a) => ({ action: a.action, rules: a.rules.filter((r) => r.state === 'broken') }))
    .filter((a) => a.rules.length > 0)
  if (affected.length === 0) return null

  return (
    <section className="space-y-3 rounded-lg border p-4 text-sm" aria-label="Business rules that apply now">
      {affected.map(({ action, rules }) => (
        <div key={action} className="space-y-2">
          <div className="flex items-center gap-2">
            <span className="font-medium">{actionLabel(action)}</span>
            {rules.some((r) => r.strength === 'hard') ? (
              <Badge variant="destructive">Blocked</Badge>
            ) : (
              <Badge variant="outline">Needs a reason</Badge>
            )}
          </div>
          {rules.map((r) => (
            <RuleNotice key={r.id} rule={r} />
          ))}
        </div>
      ))}
    </section>
  )
}
