import { Link, Outlet } from 'react-router'

export default function App() {
  return (
    <div className="mx-auto max-w-4xl space-y-6 p-6">
      <header className="flex flex-wrap items-baseline justify-between gap-4 border-b pb-3">
        <Link to="/" className="text-lg font-semibold">
          AppTemplate
        </Link>
        <nav className="flex gap-4 text-sm text-muted-foreground">
          <Link to="/" className="hover:text-foreground">
            Projects
          </Link>
          <Link to="/rules" className="hover:text-foreground">
            Rules
          </Link>
          <Link to="/admin/webhooks"className="hover:text-foreground">
            Webhooks
          </Link>
        </nav>
      </header>
      <main>
        <Outlet />
      </main>
    </div>
  )
}
