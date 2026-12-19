import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter, Route, Routes } from 'react-router'
import './index.css'
import App from './App.tsx'
import { RequirePermission } from '@/components/require-permission'
import { SessionGate } from '@/components/session-gate'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import ProjectDetailPage from '@/pages/project-detail-page'
import ProjectsPage from '@/pages/projects-page'
import RulesPage from '@/pages/rules-page'
import UsersPage from '@/pages/users-page'
import WebhooksPage from '@/pages/webhooks-page'

const queryClient = new QueryClient()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <TooltipProvider>
        <SessionGate>
          <BrowserRouter>
            <Routes>
              <Route element={<App />}>
                <Route
                  index
                  element={
                    <RequirePermission permission="projects.read">
                      <ProjectsPage />
                    </RequirePermission>
                  }
                />
                <Route
                  path="projects/:id"
                  element={
                    <RequirePermission permission="projects.read">
                      <ProjectDetailPage />
                    </RequirePermission>
                  }
                />
                <Route
                  path="rules"
                  element={
                    <RequirePermission permission="rules.read">
                      <RulesPage />
                    </RequirePermission>
                  }
                />
                <Route
                  path="admin/webhooks"
                  element={
                    <RequirePermission permission="webhooks.read">
                      <WebhooksPage />
                    </RequirePermission>
                  }
                />
                <Route
                  path="admin/users"
                  element={
                    <RequirePermission permission="users.read">
                      <UsersPage />
                    </RequirePermission>
                  }
                />
              </Route>
            </Routes>
          </BrowserRouter>
        </SessionGate>
      </TooltipProvider>
      <Toaster />
    </QueryClientProvider>
  </StrictMode>,
)
