import { Navigate } from 'react-router'
import { RequirePermission } from '@/components/require-permission'
import { visibleNav } from '@/lib/nav'
import { useCan } from '@/lib/session-context'
import ProjectsPage from '@/pages/projects-page'

/** `/`: the projects, or the first page of the user's own menu for someone who may not see them. */
export default function StartPage() {
  const can = useCan()
  const first = visibleNav(can)[0]?.items[0]
  if (!can('projects.read') && first) return <Navigate to={first.to} replace />
  return (
    <RequirePermission permission="projects.read">
      <ProjectsPage />
    </RequirePermission>
  )
}
