import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter, Route, Routes } from 'react-router'
import './index.css'
import App from './App.tsx'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import ProjectDetailPage from '@/pages/project-detail-page'
import ProjectsPage from '@/pages/projects-page'
import RulesPage from '@/pages/rules-page'
import WebhooksPage from '@/pages/webhooks-page'

const queryClient = new QueryClient()

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <TooltipProvider>
      <BrowserRouter>
        <Routes>
          <Route element={<App />}>
            <Route index element={<ProjectsPage />} />
            <Route path="projects/:id" element={<ProjectDetailPage />} />
            <Route path="rules" element={<RulesPage />} />
            <Route path="admin/webhooks" element={<WebhooksPage />} />
          </Route>
        </Routes>
      </BrowserRouter>
      </TooltipProvider>
      <Toaster />
    </QueryClientProvider>
  </StrictMode>,
)
