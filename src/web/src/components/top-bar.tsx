import { Link, useLocation } from 'react-router'
import {
  Breadcrumb,
  BreadcrumbItem,
  BreadcrumbLink,
  BreadcrumbList,
  BreadcrumbPage,
  BreadcrumbSeparator,
} from '@/components/ui/breadcrumb'
import { SidebarTrigger } from '@/components/ui/sidebar'
import { currentNav } from '@/lib/nav'
import { useCan } from '@/lib/session-context'

/**
 * Above every page: the sidebar toggle and where the user is.
 *
 * `pageTitle` is what the page calls itself: the name of a record, or nothing while that loads. The way back from a
 * record keeps the list's filters when its link passed them as `state={{ listSearch }}`.
 */
export function TopBar({ pageTitle }: { pageTitle?: string }) {
  const { pathname, state } = useLocation()
  const can = useCan()
  const current = currentNav(pathname)
  const listSearch = (state as { listSearch?: string } | null)?.listSearch ?? ''
  const list = current && !current.exact && can(current.item.permission) ? current.item : undefined
  const here = current?.exact ? current.item.label : pageTitle

  return (
    <header className="flex h-12 shrink-0 items-center gap-2 border-b px-4">
      <SidebarTrigger className="-ml-1" />
      <Breadcrumb className="min-w-0">
        <BreadcrumbList className="flex-nowrap">
          {list && (
            <BreadcrumbItem>
              <BreadcrumbLink asChild>
                <Link to={`${list.to}${listSearch}`}>{list.label}</Link>
              </BreadcrumbLink>
            </BreadcrumbItem>
          )}
          {list && here && <BreadcrumbSeparator />}
          {here && (
            <BreadcrumbItem className="min-w-0">
              <BreadcrumbPage className="truncate">{here}</BreadcrumbPage>
            </BreadcrumbItem>
          )}
        </BreadcrumbList>
      </Breadcrumb>
    </header>
  )
}
