import { lazy, StrictMode, Suspense } from 'react'
import { createRoot } from 'react-dom/client'
import { ThemeProvider } from 'next-themes'
import { BrowserRouter, Route, Routes } from 'react-router'
import './index.css'
import App from './App.tsx'
import { CacheProvider } from '@/components/cache-provider'
import { LiveUpdates } from '@/components/live-updates'
import { RequirePermission } from '@/components/require-permission'
import { SessionGate } from '@/components/session-gate'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
// example:start
import BuildingDetailPage from '@/pages/building-detail-page'
import BuildingsPage from '@/pages/buildings-page'
import ContractorDetailPage from '@/pages/contractor-detail-page'
import ContractorsPage from '@/pages/contractors-page'
import HomeDetailPage from '@/pages/home-detail-page'
import JobDetailPage from '@/pages/job-detail-page'
import JobsPage from '@/pages/jobs-page'
import MyRepairsPage from '@/pages/my-repairs-page'
import RepairDetailPage from '@/pages/repair-detail-page'
import RepairsPage from '@/pages/repairs-page'
// example:end
import ActivityPage from '@/pages/activity-page'
import AgentsPage from '@/pages/agents-page'
import AllAgentsPage from '@/pages/all-agents-page'
import NotFoundPage from '@/pages/not-found-page'
import RulesPage from '@/pages/rules-page'
import SchedulePage from '@/pages/schedule-page'
import SettingsPage from '@/pages/settings-page'
import StartPage from '@/pages/start-page'
import UsersPage from '@/pages/users-page'
import WebhooksPage from '@/pages/webhooks-page'

// The development sign-in form. Vite drops it from a production build, and `scripts/verify.sh web` checks that.
const DevSignInPage = import.meta.env.DEV ? lazy(() => import('@/dev/sign-in-page')) : null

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
      <CacheProvider>
        <TooltipProvider>
          {/* Outside the gate, which would send a signed-out user straight back here. */}
          {DevSignInPage && window.location.pathname === '/dev/sign-in' ? (
            <Suspense>
              <DevSignInPage />
            </Suspense>
          ) : (
            <SessionGate>
              <LiveUpdates />
              {/* No transitions: an input whose value lives in the URL must update at once, or the caret jumps. */}
              <BrowserRouter useTransitions={false}>
                <Routes>
                  <Route element={<App />}>
                    <Route index element={<StartPage />} />
                    {/* example:start */}
                    <Route
                      path="jobs"
                      element={
                        <RequirePermission permission="work_orders.read">
                          <JobsPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="jobs/:id"
                      element={
                        <RequirePermission permission="work_orders.read">
                          <JobDetailPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="buildings"
                      element={
                        <RequirePermission permission="buildings.read">
                          <BuildingsPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="buildings/:id"
                      element={
                        <RequirePermission permission="buildings.read">
                          <BuildingDetailPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="homes/:id"
                      element={
                        <RequirePermission permission="homes.read">
                          <HomeDetailPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="repairs"
                      element={
                        <RequirePermission permission="repairs.manage">
                          <RepairsPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="repairs/:id"
                      element={
                        <RequirePermission permission="repairs.read">
                          <RepairDetailPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="my-repairs"
                      element={
                        <RequirePermission permission="homes.own">
                          <MyRepairsPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="contractors"
                      element={
                        <RequirePermission permission="contractors.read">
                          <ContractorsPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="contractors/:id"
                      element={
                        <RequirePermission permission="contractors.read">
                          <ContractorDetailPage />
                        </RequirePermission>
                      }
                    />
                    {/* example:end */}
                    <Route
                      path="activity"
                      element={
                        <RequirePermission permission="history.read">
                          <ActivityPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="schedule"
                      element={
                        <RequirePermission permission="schedule.read">
                          <SchedulePage />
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
                      path="settings"
                      element={
                        <RequirePermission permission="settings.read">
                          <SettingsPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="agents"
                      element={
                        <RequirePermission permission="agents.connect">
                          <AgentsPage />
                        </RequirePermission>
                      }
                    />
                    <Route
                      path="admin/agents"
                      element={
                        <RequirePermission permission="users.read">
                          <AllAgentsPage />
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
          )}
        </TooltipProvider>
        <Toaster />
      </CacheProvider>
    </ThemeProvider>
  </StrictMode>,
)
