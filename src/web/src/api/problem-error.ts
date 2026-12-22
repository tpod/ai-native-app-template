import { runQuery, type Problem, type QueryInput, type QueryName, type QueryResult } from './actions'

/** The Api answered a query with a problem. A request without any answer fails with another error. */
export class ProblemError extends Error {
  readonly problem: Problem

  constructor(problem: Problem) {
    super(problem.detail || problem.title)
    this.name = 'ProblemError'
    this.problem = problem
  }
}

/** Runs a query and throws a `ProblemError` instead of returning a problem, so a failed refetch keeps the data it had. */
export async function readQuery<N extends QueryName>(name: N, input: QueryInput<N>): Promise<QueryResult<N>> {
  const result = await runQuery(name, input)
  if ('problem' in result) throw new ProblemError(result.problem)
  return result.data
}

/** The problem the Api answered with; undefined when it did not answer. */
export function problemOf(error: unknown): Problem | undefined {
  return error instanceof ProblemError ? error.problem : undefined
}

/** The record is gone, or the user may no longer see it. */
export function isRefused(problem: Problem | undefined): boolean {
  return problem?.status === 403 || problem?.status === 404
}
