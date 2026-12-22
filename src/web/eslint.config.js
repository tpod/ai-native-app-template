import js from '@eslint/js'
import reactHooks from 'eslint-plugin-react-hooks'
import reactRefresh from 'eslint-plugin-react-refresh'
import globals from 'globals'
import tseslint from 'typescript-eslint'

export default tseslint.config(
  // wwwroot output is the build target; src/components/ui, its hook and the generated schema are not hand-written.
  {
    ignores: [
      'node_modules',
      '../AppTemplate.Api/wwwroot',
      'src/components/ui',
      'src/hooks/use-mobile.ts',
      'src/api/schema.d.ts',
    ],
  },
  {
    files: ['**/*.{ts,tsx}'],
    extends: [js.configs.recommended, ...tseslint.configs.recommended, reactHooks.configs.flat.recommended],
    plugins: { 'react-refresh': reactRefresh },
    languageOptions: { globals: globals.browser },
    rules: {
      'react-refresh/only-export-components': ['warn', { allowConstantExport: true }],
    },
  },
  {
    // Playwright hands a fixture its callback as `use`, which looks like React's hook.
    files: ['e2e/**'],
    // A test page is an entry point: nothing imports it.
    rules: { 'react-hooks/rules-of-hooks': 'off', 'react-refresh/only-export-components': 'off' },
  },
)
