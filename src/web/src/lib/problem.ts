import type { Problem } from '@/api/actions'

export type FieldFailure = { field: string; message: string; suggestion: string }

/** A list member of `details`, such as `fields` of `validation.failed` or `rules` of `rule.blocked`; empty when absent. */
export function detailList<T>(details: unknown, member: string): T[] {
  const list = (details as Record<string, unknown> | null | undefined)?.[member]
  return Array.isArray(list) ? (list as T[]) : []
}

/**
 * What is wrong with each input field of a `validation.failed`, and how to fix it. A member of a list, such as
 * `events[0]`, counts as the list. Empty for any other problem.
 */
export function fieldErrors(problem: Problem): Record<string, string> {
  if (problem.code !== 'validation.failed') return {}
  const errors: Record<string, string> = {}
  for (const failure of detailList<FieldFailure>(problem.details, 'fields')) {
    const field = failure.field.replace(/\[\d+\]$/, '')
    errors[field] ??= [failure.message, failure.suggestion].filter(Boolean).join(' ')
  }
  return errors
}
