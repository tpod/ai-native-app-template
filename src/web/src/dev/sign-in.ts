import { isProblem, type Result } from '@/api/actions'
import { baseUrl } from '@/api/client'

/**
 * Sends the development sign-in form, which sets the session cookie. Answers with where to go: the Api checks that it is
 * a path on this site. Not in the typed client, because the endpoint exists only in Development. Throws without an answer.
 */
export async function devSignIn(username: string, roles: string[], returnUrl: string): Promise<Result<{ returnUrl: string }>> {
  const body = new URLSearchParams({ username, returnUrl })
  for (const role of roles) body.append('role', role)
  const response = await fetch(`${baseUrl}/api/auth/sign-in`, { method: 'POST', body })
  const answer: unknown = await response.json().catch(() => undefined)
  if (response.ok) return { data: answer as { returnUrl: string } }
  if (isProblem(answer)) return { problem: answer }
  throw new Error(`Signing in failed (status ${response.status}).`)
}
