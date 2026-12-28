import {
  ActivityIcon,
  BotIcon,
  CalendarClockIcon,
  ScaleIcon,
  SlidersHorizontalIcon,
  UsersIcon,
  WebhookIcon,
  type LucideIcon,
} from 'lucide-react'
// example:start
import { Building2Icon, ClipboardListIcon, HardHatIcon, WrenchIcon } from 'lucide-react'
import { buildingList, contractorList, repairList, workOrderList } from '@/api/housing-queries'
// example:end
import { agentList, allAgentList, userList, webhookList } from '@/api/queries'
import { firstPage } from '@/lib/paged-list'
import type { AnyQuery } from '@/lib/prefetch'

export type NavItem = {
  to: string
  label: string
  icon: LucideIcon
  group: 'main' | 'admin'
  /** The link shows only to users who may open the page: the same permission as its route in `main.tsx`. */
  permission: string
  /** Path prefixes of the record pages below this one, e.g. `/buildings/`. */
  sections?: string[]
  /** The list this page shows first. It is loaded once the page the user came for has what it needs. */
  preload?: () => AnyQuery
}

/** Every page that has a link of its own. The sidebar and the breadcrumbs read this, and `/` opens the first one a user may see. */
export const navItems: NavItem[] = [
  // example:start
  {
    to: '/repairs',
    label: 'Repairs',
    icon: WrenchIcon,
    group: 'main',
    permission: 'repairs.manage',
    sections: ['/repairs/'],
    preload: () => repairList.page(firstPage),
  },
  {
    to: '/my-repairs',
    label: 'My repairs',
    icon: WrenchIcon,
    group: 'main',
    permission: 'homes.own',
    // A repair has one page, whoever reads it.
    sections: ['/repairs/'],
    preload: () => repairList.page({ ...firstPage, mine: true }),
  },
  {
    to: '/jobs',
    label: 'Jobs',
    icon: ClipboardListIcon,
    group: 'main',
    permission: 'work_orders.read',
    sections: ['/jobs/'],
    preload: () => workOrderList.page(firstPage),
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
  // example:end
  // No preload: every change of any record would make it load again.
  { to: '/activity', label: 'Activity', icon: ActivityIcon, group: 'main', permission: 'history.read' },
  // No preload, for the same reason.
  { to: '/schedule', label: 'Schedule', icon: CalendarClockIcon, group: 'main', permission: 'schedule.read' },
  // No preload: the change stream says nothing about rules, so they are read again each time they are shown.
  { to: '/rules', label: 'Rules', icon: ScaleIcon, group: 'main', permission: 'rules.read' },
  // No preload: a planned value comes into force without any change the stream could report.
  { to: '/settings', label: 'Settings', icon: SlidersHorizontalIcon, group: 'main', permission: 'settings.read' },
  {
    to: '/agents',
    label: 'My agents',
    icon: BotIcon,
    group: 'main',
    permission: 'agents.connect',
    preload: () => agentList.page(firstPage),
  },
  {
    to: '/admin/agents',
    label: 'Agents',
    icon: BotIcon,
    group: 'admin',
    permission: 'users.read',
    preload: () => allAgentList.page(firstPage),
  },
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

/**
 * The page an address belongs to, and whether it is that page itself or a record below it. A record can be below two
 * pages, such as a repair: then it belongs to the one this user may open.
 */
export function currentNav(pathname: string, can: (permission: string) => boolean): { item: NavItem; exact: boolean } | undefined {
  // The router matches paths without regard to case, so this does too.
  const path = pathname.toLowerCase()
  const items = navItems.filter(({ to, sections }) => path === to || sections?.some((section) => path.startsWith(section)))
  const item = items.find(({ permission }) => can(permission)) ?? items[0]
  return item && { item, exact: path === item.to }
}
