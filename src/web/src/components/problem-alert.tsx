import type { ReactNode } from 'react'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import type { Problem } from '@/api/actions'
import { RuleNotice, type BrokenRule } from '@/components/rule-notice'

type Props = { problem: Problem; children?: ReactNode }

type FieldFailure = { field: string; message: string; suggestion: string }

/** A list member of `details`, such as `fields` of `validation.failed` or `rules` of `rule.blocked`; empty when absent. */
function detailList<T>(details: unknown, member: string): T[] {
  const list = (details as Record<string, unknown> | null | undefined)?.[member]
  return Array.isArray(list) ? (list as T[]) : []
}

/**
 * Renders a ProblemDetails error: title, detail, each failed field, each broken business rule with its sources,
 * suggestion and a small trace id. `children` holds optional actions.
 */
export function ProblemAlert({ problem, children }: Props) {
  const fields = detailList<FieldFailure>(problem.details, 'fields')
  const rules = detailList<BrokenRule>(problem.details, 'rules')
  return (
    <Alert variant="destructive">
      <AlertTitle>
        {problem.title} <span className="font-mono text-xs font-normal">({problem.code})</span>
      </AlertTitle>
      <AlertDescription>
        {/* Each rule repeats its own part of the detail. */}
        {rules.length === 0 ? <p>{problem.detail}</p> : rules.map((r) => <RuleNotice key={r.id} rule={r} />)}
        {fields.length > 0 && (
          <ul className="list-disc pl-5">
            {fields.map((f, i) => (
              <li key={`${f.field}-${i}`}>
                {f.field}: {f.message} <span className="text-muted-foreground">{f.suggestion}</span>
              </li>
            ))}
          </ul>
        )}
        {problem.suggestion && <p className="text-muted-foreground">{problem.suggestion}</p>}
        {problem.traceId && <p className="font-mono text-xs text-muted-foreground">trace {problem.traceId}</p>}
        {children}
      </AlertDescription>
    </Alert>
  )
}
