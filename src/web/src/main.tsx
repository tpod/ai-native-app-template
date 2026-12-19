import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter, Route, Routes } from 'react-router'
import './index.css'
import App from './App.tsx'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import NotFoundPage from '@/pages/not-found-page'
import ProjectDetailPage from '@/pages/project-detail-page'
import ProjectsPage from '@/pages/projects-page'
import RulesPage from '@/pages/rules-page'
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
    <QueryClientProvider client={queryClient}>
      <TooltipProvider>
      {/* No transitions: an input whose value lives in the URL must update at once, or the caret jumps. */}
      <BrowserRouter useTransitions={false}>
        <Routes>
          <Route element={<App />}>
            <Route index element={<ProjectsPage />} />
            <Route path="projects/:id" element={<ProjectDetailPage />} />
            <Route path="rules" element={<RulesPage />} />
            <Route path="admin/webhooks" element={<WebhooksPage />} />
            <Route path="*" element={<NotFoundPage />} />
          </Route>
        </Routes>
      </BrowserRouter>
      </TooltipProvider>
      <Toaster />
    </QueryClientProvider>
  </StrictMode>,
)
