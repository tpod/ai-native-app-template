import { useEffect, useRef, type ReactNode } from 'react'
import { useMutation } from '@tanstack/react-query'
import { cn } from 'cn'
import { Link, Outlet, useLocation, useNavigationType } from 'react-router'
import { toast } from 'sonner'
import { signOut } from '@/api/session'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { MAIN_ID, focusMain } from '@/lib/focus'
import { useCan, useSession } from '@/lib/session-context'

type NavLink = {
  to: string
  label: string
  /** The link shows only to users who may open the page. */
  permission: string
  /** Path prefix of the pages below this one, for a link whose own path does not cover them. */
  section?: string
}

const links: NavLink[] = [
  { to: '/', label: 'Projects', permission: 'projects.read', section: '/projects/' },
  { to: '/rules', label: 'Rules', permission: 'rules.read' },
  { to: '/admin/webhooks', label: 'Webhooks', permission: 'webhooks.read' },
  { to: '/admin/users', label: 'Users', permission: 'users.read' },
]

type NavItemProps = Pick<NavLink, 'to' | 'section'> & { children: ReactNode }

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
  const { provider, user } = useSession()
  const can = useCan()
  const leave = useMutation({ mutationFn: signOut, onError: (error) => toast.error(error.message) })
  useFocusOnNavigation()
  return (
    <div className="mx-auto max-w-4xl space-y-6 p-6">
      <header className="flex flex-wrap items-center justify-between gap-4 border-b pb-3">
        <Link to="/" className="text-lg font-semibold">
          AppTemplate
        </Link>
        <nav className="flex flex-wrap gap-4 text-sm text-muted-foreground">
          {links
            .filter((link) => can(link.permission))
            .map((link) => (
              <NavItem key={link.to} to={link.to} section={link.section}>
                {link.label}
              </NavItem>
            ))}
        </nav>
        <div className="flex min-w-0 items-center gap-2 text-sm">
          {provider === 'dev' && <Badge variant="outline">Dev sign-in</Badge>}
          <span className="max-w-48 truncate" title={user.name}>
            {user.name}
          </span>
          <Button size="sm" variant="ghost" disabled={leave.isPending} onClick={() => leave.mutate()}>
            Sign out
          </Button>
        </div>
      </header>
      <main id={MAIN_ID} tabIndex={-1} className="outline-none">
        {user.roles.length === 0 ? (
          <p className="text-muted-foreground">You have no access yet. Ask an administrator for a role.</p>
        ) : (
          <Outlet />
        )}
      </main>
    </div>
  )
}
