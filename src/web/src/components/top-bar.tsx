import { useLocation } from 'react-router'
import { Breadcrumb, BreadcrumbItem, BreadcrumbList, BreadcrumbPage } from '@/components/ui/breadcrumb'
import { SidebarTrigger } from '@/components/ui/sidebar'
import { currentNav } from '@/lib/nav'

/** Above every page: the sidebar toggle and where the user is. */
export function TopBar() {
  const current = currentNav(useLocation().pathname)
  return (
    <header className="flex h-12 shrink-0 items-center gap-2 border-b px-4">
      <SidebarTrigger className="-ml-1" />
      <Breadcrumb>
        <BreadcrumbList>
          {current && (
            <BreadcrumbItem>
              <BreadcrumbPage>{current.item.label}</BreadcrumbPage>
            </BreadcrumbItem>
          )}
        </BreadcrumbList>
      </Breadcrumb>
    </header>
  )
}
