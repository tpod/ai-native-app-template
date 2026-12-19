import { useMutation } from '@tanstack/react-query'
import { Link, Outlet } from 'react-router'
import { toast } from 'sonner'
import { signOut } from '@/api/session'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { useCan, useSession } from '@/lib/session-context'

/** The header links, each shown to users who may open the page. */
const links = [
  { to: '/', label: 'Projects', permission: 'projects.read' },
  { to: '/rules', label: 'Rules', permission: 'rules.read' },
  { to: '/admin/webhooks', label: 'Webhooks', permission: 'webhooks.read' },
  { to: '/admin/users', label: 'Users', permission: 'users.read' },
]

export default function App() {
  const { provider, user } = useSession()
  const can = useCan()
  const leave = useMutation({ mutationFn: signOut, onError: (error) => toast.error(error.message) })

  return (
    <div className="mx-auto max-w-4xl space-y-6 p-6">
      <header className="flex flex-wrap items-center justify-between gap-4 border-b pb-3">
        <Link to="/" className="text-lg font-semibold">
          AppTemplate
        </Link>
        <nav className="flex gap-4 text-sm text-muted-foreground">
          {links
            .filter((link) => can(link.permission))
            .map((link) => (
              <Link key={link.to} to={link.to} className="hover:text-foreground">
                {link.label}
              </Link>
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
      <main>
        {user.roles.length === 0 ? (
          <p className="text-muted-foreground">You have no access yet. Ask an administrator for a role.</p>
        ) : (
          <Outlet />
        )}
      </main>
    </div>
  )
}
