import { useEffect } from 'react'
import { BoxIcon } from 'lucide-react'
import { Link, useLocation } from 'react-router'
import {
  Sidebar,
  SidebarContent,
  SidebarFooter,
  SidebarGroup,
  SidebarGroupContent,
  SidebarGroupLabel,
  SidebarHeader,
  SidebarMenu,
  SidebarMenuButton,
  SidebarMenuItem,
  useSidebar,
} from '@/components/ui/sidebar'
import { UserMenu } from '@/components/user-menu'
import { recoverFocus } from '@/lib/focus'
import { currentNav, visibleNav } from '@/lib/nav'
import { useCan } from '@/lib/session-context'

/** Inside the drawer, so it goes away with it. The toggle is not the drawer's own trigger, so Radix leaves focus nowhere. */
function ReturnFocusToToggle() {
  useEffect(
    () => () => {
      // Later, when the drawer's elements are gone. After a navigation, focus is on the new page and stays there.
      setTimeout(() => recoverFocus(document.querySelector<HTMLElement>('[data-sidebar="trigger"]')))
    },
    [],
  )
  return null
}

/** The app's navigation, from `src/lib/nav.ts`. It collapses to icons, and on a phone it is a drawer. */
export function AppSidebar() {
  const { pathname } = useLocation()
  const { isMobile, setOpenMobile } = useSidebar()
  const can = useCan()
  const current = currentNav(pathname, can)
  const close = () => setOpenMobile(false)

  return (
    <Sidebar collapsible="icon">
      {isMobile && <ReturnFocusToToggle />}
      <SidebarHeader>
        <SidebarMenu>
          <SidebarMenuItem>
            <SidebarMenuButton asChild tooltip="AppTemplate" className="font-semibold">
              <Link to="/" onClick={close}>
                <BoxIcon className="text-sidebar-primary" />
                <span>AppTemplate</span>
              </Link>
            </SidebarMenuButton>
          </SidebarMenuItem>
        </SidebarMenu>
      </SidebarHeader>
      <SidebarContent>
        <nav aria-label="Main">
          {visibleNav(can).map((group) => (
            <SidebarGroup key={group.label ?? ''}>
              {group.label && <SidebarGroupLabel>{group.label}</SidebarGroupLabel>}
              <SidebarGroupContent>
                <SidebarMenu>
                  {group.items.map((item) => {
                    const active = current?.item === item
                    return (
                      <SidebarMenuItem key={item.to}>
                        <SidebarMenuButton asChild isActive={active} tooltip={item.label}>
                          <Link
                            to={item.to}
                            aria-current={active ? (current.exact ? 'page' : 'true') : undefined}
                            onClick={close}
                          >
                            <item.icon />
                            <span>{item.label}</span>
                          </Link>
                        </SidebarMenuButton>
                      </SidebarMenuItem>
                    )
                  })}
                </SidebarMenu>
              </SidebarGroupContent>
            </SidebarGroup>
          ))}
        </nav>
      </SidebarContent>
      <SidebarFooter>
        <UserMenu />
      </SidebarFooter>
    </Sidebar>
  )
}
