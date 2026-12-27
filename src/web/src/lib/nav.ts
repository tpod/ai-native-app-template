import {
  ActivityIcon,
  Building2Icon,
  FolderIcon,
  HardHatIcon,
  ScaleIcon,
  SlidersHorizontalIcon,
  UsersIcon,
  WebhookIcon,
  type LucideIcon,
} from 'lucide-react'
import { buildingList, contractorList } from '@/api/housing-queries'
import { projectList } from '@/api/project-queries'
import { userList, webhookList } from '@/api/queries'
import { firstPage } from '@/lib/paged-list'
import type { AnyQuery } from '@/lib/prefetch'

export type NavItem = {
  to: string
  label: string
  icon: LucideIcon
  group: 'main' | 'admin'
  /** The link shows only to users who may open the page: the same permission as its route in `main.tsx`. */
  permission: string
  /** Path prefixes of the record pages below this one, e.g. `/projects/`. */
  sections?: string[]
  /** The list this page shows first. It is loaded once the page the user came for has what it needs. */
  preload?: () => AnyQuery
}

/** Every page that has a link of its own. The sidebar and the breadcrumbs read this. */
export const navItems: NavItem[] = [
  {
    to: '/',
    label: 'Projects',
    icon: FolderIcon,
    group: 'main',
    permission: 'projects.read',
    sections: ['/projects/'],
    preload: () => projectList.page(firstPage),
  },
  {
    to: '/buildings',
    label: 'Buildings',
    icon: Building2Icon,
    group: 'main',
    permission: 'buildings.read',
    sections: ['/buildings/', '/homes/'],
    preload: () => buildingList.page(firstPage),
  },
  {
    to: '/contractors',
    label: 'Contractors',
    icon: HardHatIcon,
    group: 'main',
    permission: 'contractors.read',
    sections: ['/contractors/'],
    preload: () => contractorList.page(firstPage),
  },
  // No preload: every change of any record would make it load again.
  { to: '/activity', label: 'Activity', icon: ActivityIcon, group: 'main', permission: 'history.read' },
  // No preload: the change stream says nothing about rules, so they are read again each time they are shown.
  { to: '/rules', label: 'Rules', icon: ScaleIcon, group: 'main', permission: 'rules.read' },
  // No preload: a planned value comes into force without any change the stream could report.
  { to: '/settings', label: 'Settings', icon: SlidersHorizontalIcon, group: 'main', permission: 'settings.read' },
  {
    to: '/admin/webhooks',
    label: 'Webhooks',
    icon: WebhookIcon,
    group: 'admin',
    permission: 'webhooks.read',
    preload: () => webhookList({}),
  },
  {
    to: '/admin/users',
    label: 'Users',
    icon: UsersIcon,
    group: 'admin',
    permission: 'users.read',
    preload: () => userList.page(firstPage),
  },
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
  const item = navItems.find(({ to, sections }) => path === to || sections?.some((section) => path.startsWith(section)))
  return item && { item, exact: path === item.to }
}
