import { FolderIcon, ScaleIcon, UsersIcon, WebhookIcon, type LucideIcon } from 'lucide-react'

export type NavItem = {
  to: string
  label: string
  icon: LucideIcon
  group: 'main' | 'admin'
  /** The link shows only to users who may open the page: the same permission as its route in `main.tsx`. */
  permission: string
  /** Path prefix of the record pages below this one, e.g. `/projects/`. */
  section?: string
}

/** Every page that has a link of its own. The sidebar and the breadcrumbs read this. */
export const navItems: NavItem[] = [
  { to: '/', label: 'Projects', icon: FolderIcon, group: 'main', permission: 'projects.read', section: '/projects/' },
  { to: '/rules', label: 'Rules', icon: ScaleIcon, group: 'main', permission: 'rules.read' },
  { to: '/admin/webhooks', label: 'Webhooks', icon: WebhookIcon, group: 'admin', permission: 'webhooks.read' },
  { to: '/admin/users', label: 'Users', icon: UsersIcon, group: 'admin', permission: 'users.read' },
]

export type NavGroup = { label?: string; items: NavItem[] }

/** The links this user may follow. A group without links is left out. */
export function visibleNav(can: (permission: string) => boolean): NavGroup[] {
  const allowed = navItems.filter((item) => can(item.permission))
  return [
    { items: allowed.filter((item) => item.group === 'main') },
    { label: 'Administration', items: allowed.filter((item) => item.group === 'admin') },
  ].filter((group) => group.items.length > 0)
}

/** The page an address belongs to, and whether it is that page itself or a record below it. */
export function currentNav(pathname: string): { item: NavItem; exact: boolean } | undefined {
  // The router matches paths without regard to case, so this does too.
  const path = pathname.toLowerCase()
  const item = navItems.find(({ to, section }) => path === to || (section && path.startsWith(section)))
  return item && { item, exact: path === item.to }
}
