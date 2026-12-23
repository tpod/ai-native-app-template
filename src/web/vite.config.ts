import { createHash } from 'node:crypto'
import { readdirSync, readFileSync } from 'node:fs'
import path from 'node:path'
import tailwindcss from '@tailwindcss/vite'
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

const apiTarget =
  process.env.services__api__https__0 ?? process.env.services__api__http__0 ?? 'http://localhost:5180'

/**
 * A hash of the Api's contract and of all code that shapes its answers for the cache. The browser keeps answers between
 * visits, and a page could fail on one that other code stored, so stored data is found only by the same format.
 */
function cacheFormat() {
  const api = path.resolve(import.meta.dirname, 'src/api')
  const files = readdirSync(api, { recursive: true, encoding: 'utf8' })
    .filter((file) => file.endsWith('.ts') && !file.endsWith('.test.ts'))
    // The same names on every system, so that every build of the same code has the same hash.
    .map((file) => `src/api/${file.replaceAll(path.sep, '/')}`)
  const hash = createHash('sha256')
  for (const file of ['openapi.json', ...files.sort()]) {
    hash.update(file).update('\0').update(readFileSync(path.resolve(import.meta.dirname, file))).update('\0')
  }
  return hash.digest('hex')
}

// https://vite.dev/config/
export default defineConfig({
  plugins: [react(), tailwindcss()],
  define: { __CACHE_FORMAT__: JSON.stringify(cacheFormat()) },
  resolve: {
    alias: { '@': path.resolve(import.meta.dirname, './src') },
  },
  build: {
    outDir: '../AppTemplate.Api/wwwroot',
    emptyOutDir: true,
  },
  server: {
    proxy: {
      '/api': { target: apiTarget, changeOrigin: true, secure: false },
      '/mcp': { target: apiTarget, changeOrigin: true, secure: false },
    },
  },
})
