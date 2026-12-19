import { useEffect, useRef, type ReactNode } from 'react'
import { cn } from 'cn'
import { Link, Outlet, useLocation, useNavigationType } from 'react-router'
import { MAIN_ID, focusMain } from '@/lib/focus'

type NavItemProps = {
  to: string
  /** Path prefix of the pages below this one, for a link whose own path does not cover them. */
  section?: string
  children: ReactNode
}

function NavItem({ to, section, children }: NavItemProps) {
  const { pathname } = useLocation()
  const current = pathname === to ? 'page' : section && pathname.startsWith(section) ? 'true' : undefined
  return (
    <Link
      to={to}
      aria-current={current}
      className={cn('underline-offset-8 hover:text-foreground', current && 'font-medium text-foreground underline decoration-2')}
    >
      {children}
    </Link>
  )
}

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

export default function App() {
  useFocusOnNavigation()
  return (
    <div className="mx-auto max-w-4xl space-y-6 p-6">
      <header className="flex flex-wrap items-baseline justify-between gap-4 border-b pb-3">
        <Link to="/" className="text-lg font-semibold">
          AppTemplate
        </Link>
        <nav className="flex gap-4 text-sm text-muted-foreground">
          <NavItem to="/" section="/projects/">
            Projects
          </NavItem>
          <NavItem to="/rules">Rules</NavItem>
          <NavItem to="/admin/webhooks">Webhooks</NavItem>
        </nav>
      </header>
      <main id={MAIN_ID} tabIndex={-1} className="outline-none">
        <Outlet />
      </main>
    </div>
  )
}
