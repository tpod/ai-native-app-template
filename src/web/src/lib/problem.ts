import type { Problem } from '@/api/actions'

export type FieldFailure = { field: string; message: string; suggestion: string }

/** A list member of `details`, such as `fields` of `validation.failed` or `rules` of `rule.blocked`; empty when absent. */
export function detailList<T>(details: unknown, member: string): T[] {
  const list = (details as Record<string, unknown> | null | undefined)?.[member]
  return Array.isArray(list) ? (list as T[]) : []
}

/** What is wrong with one input field and how to fix it, or undefined when the problem is not about that field. */
export function fieldError(problem: Problem, field: string) {
  const failure = detailList<FieldFailure>(problem.details, 'fields').find((f) => f.field === field)
  return failure && [failure.message, failure.suggestion].filter(Boolean).join(' ')
}
