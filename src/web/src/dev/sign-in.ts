import { isProblem, type Result } from '@/api/actions'
import { baseUrl } from '@/api/client'

/**
 * Sends the development sign-in form, which sets the session cookie. Answers with where to go: the Api checks that it is
 * a path on this site. Not in the typed client, because the endpoint exists only in Development. Throws without an answer.
 *
 * @param roles Exactly the roles to hold, or undefined to keep the ones they have; a new user is then an administrator.
 */
export async function devSignIn(username: string, roles: string[] | undefined, returnUrl: string): Promise<Result<{ returnUrl: string }>> {
  const body = new URLSearchParams({ username, returnUrl })
  if (roles === undefined) body.append('keepRoles', 'true')
  else for (const role of roles) body.append('role', role)
  const response = await fetch(`${baseUrl}/api/auth/sign-in`, { method: 'POST', body })
  const answer: unknown = await response.json().catch(() => undefined)
  if (response.ok) return { data: answer as { returnUrl: string } }
  if (isProblem(answer)) return { problem: answer }
  throw new Error(`Signing in failed (status ${response.status}).`)
}
