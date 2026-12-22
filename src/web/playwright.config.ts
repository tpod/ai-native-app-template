import { once } from 'node:events'
import { createServer, type AddressInfo } from 'node:net'
import { defineConfig, devices } from '@playwright/test'

/** A port nobody uses, chosen by the system. */
async function freePort() {
  const server = createServer().listen(0, 'localhost')
  await once(server, 'listening')
  const { port } = server.address() as AddressInfo
  server.close()
  await once(server, 'close')
  return port
}

// A new port for every run, so that checkouts can test at the same time. Each worker reads this file again and inherits
// the environment, which is how all of them get the port of the run.
process.env.E2E_PORT ??= String(await freePort())
const port = process.env.E2E_PORT
const url = `http://localhost:${port}`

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
    command: `npm run dev -- --port ${port} --strictPort`,
    url,
    // Never someone else's server: it could serve another checkout.
    reuseExistingServer: false,
  },
})
