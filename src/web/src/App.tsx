import { useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Outlet, useLocation, useNavigationType } from 'react-router'
import { AppSidebar } from '@/components/app-sidebar'
import { DialogHost } from '@/components/dialog-host'
import { TopBar } from '@/components/top-bar'
import { Button } from '@/components/ui/button'
import { SidebarProvider } from '@/components/ui/sidebar'
import { sinceLastUse } from '@/lib/background'
import { SESSION_REFRESH_MS } from '@/lib/cache-config'
import { MAIN_ID, focusMain } from '@/lib/focus'
import { PageTitleContext } from '@/lib/page-title-context'
import { useSession } from '@/lib/session-context'
import { sidebarWasOpen } from '@/lib/sidebar-state'

/** Without this, focus stays on a link the new page no longer has, and a screen reader says nothing. */
function useFocusOnNavigation() {
  const { pathname } = useLocation()
  const navigationType = useNavigationType()
  const previous = useRef(pathname)
  useEffect(() => {
    if (previous.current === pathname) return
    previous.current = pathname
    // On back and forward the browser restores the scroll position; leave it alone.
    focusMain({ preventScroll: navigationType === 'POP' })
  }, [pathname, navigationType])
}

/** A page shown from the cache sends no request, so moving around would otherwise not extend the session. */
function useSessionInUse() {
  const client = useQueryClient()
  const { pathname, search } = useLocation()
  useEffect(() => {
    if (sinceLastUse() > SESSION_REFRESH_MS) void client.invalidateQueries({ queryKey: ['session'] })
  }, [client, pathname, search])
}

/** First in the tab order, and visible only while it has focus. It does not follow its link, which would add to the address. */
function SkipLink() {
  return (
    <Button asChild variant="outline" className="sr-only focus:not-sr-only focus:fixed focus:top-2 focus:left-2 focus:z-50">
      <a
        href={`#${MAIN_ID}`}
        onClick={(event) => {
          event.preventDefault()
          focusMain()
        }}
      >
        Skip to content
      </a>
    </Button>
  )
}

/** The shell around every page. */
export default function App() {
  const { user } = useSession()
  const [pageTitle, setPageTitle] = useState<string>()
  useFocusOnNavigation()
  useSessionInUse()
  return (
    <SidebarProvider defaultOpen={sidebarWasOpen(document.cookie)}>
      <SkipLink />
      <AppSidebar />
      {/* Not shadcn's SidebarInset: it is a <main> itself, and the top bar does not belong in one. */}
      <div className="flex min-w-0 flex-1 flex-col">
        <TopBar pageTitle={pageTitle} />
        <main id={MAIN_ID} tabIndex={-1} className="flex-1 outline-none">
          <div className="mx-auto w-full max-w-7xl p-4 md:p-6">
            {user.roles.length === 0 ? (
              <p className="text-muted-foreground">You have no access yet. Ask an administrator for a role.</p>
            ) : (
              <PageTitleContext value={setPageTitle}>
                <DialogHost>
                  <Outlet />
                </DialogHost>
              </PageTitleContext>
            )}
          </div>
        </main>
      </div>
    </SidebarProvider>
  )
}
