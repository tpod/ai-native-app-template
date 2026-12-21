import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { ThemeProvider } from 'next-themes'
import { BrowserRouter, Route, Routes } from 'react-router'
import './index.css'
import App from './App.tsx'
import { LiveUpdates } from '@/components/live-updates'
import { RequirePermission } from '@/components/require-permission'
import { SessionGate } from '@/components/session-gate'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import NotFoundPage from '@/pages/not-found-page'
import ProjectDetailPage from '@/pages/project-detail-page'
import ProjectsPage from '@/pages/projects-page'
import RulesPage from '@/pages/rules-page'
import UsersPage from '@/pages/users-page'
import WebhooksPage from '@/pages/webhooks-page'

const queryClient = new QueryClient({
  defaultOptions: {
    // One retry hides a blip; more only keep "Loading…" up for seconds before the error and its "Try again" button.
    // `always`: without it, an offline browser pauses a request instead of failing it.
    queries: { retry: 1, networkMode: 'always' },
    mutations: { networkMode: 'always' },
  },
})

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {/* Its script is for server rendering. Here it never runs and React warns about it, so it is marked as data. */}
    <ThemeProvider
      attribute="class"
      defaultTheme="system"
      enableSystem
      disableTransitionOnChange
      scriptProps={{ type: 'application/json' }}
    >
      <QueryClientProvider client={queryClient}>
        <TooltipProvider>
          <SessionGate>
            <LiveUpdates />
            {/* No transitions: an input whose value lives in the URL must update at once, or the caret jumps. */}
            <BrowserRouter useTransitions={false}>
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
                  <Route path="*" element={<NotFoundPage />} />
                </Route>
              </Routes>
            </BrowserRouter>
          </SessionGate>
        </TooltipProvider>
        <Toaster />
      </QueryClientProvider>
    </ThemeProvider>
  </StrictMode>,
)
