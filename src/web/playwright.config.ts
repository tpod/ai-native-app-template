import { defineConfig, devices } from '@playwright/test'

const url = 'http://localhost:5199'

/** The tests in `e2e/` run the web app on Vite's dev server and answer every Api request themselves. */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  // Enough for a suite of this size, and a browser per core would not fit in a small machine's memory.
  workers: 2,
  // The first page waits for Vite to prepare every module, which takes longer than the default 5 s on a busy machine.
  expect: { timeout: 15_000 },
  reporter: 'list',
  use: { baseURL: url, trace: 'retain-on-failure' },
  projects: [{ name: 'chromium', use: devices['Desktop Chrome'] }],
  webServer: {
    command: 'npm run dev -- --port 5199 --strictPort',
    url,
    // Never someone else's server: it could serve another checkout.
    reuseExistingServer: false,
  },
})
