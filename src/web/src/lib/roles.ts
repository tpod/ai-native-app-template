import type { SessionUser } from '@/api/session'

export type Role = SessionUser['roles'][number]

/** A role added to the Api fails the type check here until it has a name. */
export const roleNames: Record<Role, string> = {
  admin: 'Admin',
  member: 'Member',
  viewer: 'Viewer',
  officer: 'Officer', // example:line
  tenant: 'Tenant', // example:line
  contractor: 'Contractor', // example:line
}
