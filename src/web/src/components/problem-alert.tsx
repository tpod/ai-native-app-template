import type { ReactNode } from 'react'
import { Alert, AlertDescription, AlertTitle } from '@/components/ui/alert'
import type { Problem } from '@/api/actions'

type Props = { problem: Problem; children?: ReactNode }

type FieldFailure = { field: string; message: string; suggestion: string }

/** `details.fields` of `validation.failed`; empty for every other error. */
function fieldFailures(details: unknown): FieldFailure[] {
  const fields = (details as { fields?: unknown } | null | undefined)?.fields
  return Array.isArray(fields) ? (fields as FieldFailure[]) : []
}

/** Renders a ProblemDetails error: title, detail, each failed field, suggestion and a small trace id. `children` holds optional actions. */
export function ProblemAlert({ problem, children }: Props) {
  const fields = fieldFailures(problem.details)
  return (
    <Alert variant="destructive">
      <AlertTitle>
        {problem.title} <span className="font-mono text-xs font-normal">({problem.code})</span>
      </AlertTitle>
      <AlertDescription>
        <p>{problem.detail}</p>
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
