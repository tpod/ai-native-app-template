import { expect, it } from 'vitest'
import { claudeCommand, codexCommands } from './agent-commands'

const origin = 'https://app.example.com'

it('connects Claude Code with the token in a header', () => {
  expect(claudeCommand(origin, 'agt_x')).toBe(
    'claude mcp add --transport http app https://app.example.com/mcp --header "Authorization: Bearer agt_x"',
  )
})

it('connects Codex with the token in a variable, which is all it takes', () => {
  expect(codexCommands(origin, 'agt_x')).toEqual({
    add: 'codex mcp add app --url https://app.example.com/mcp --bearer-token-env-var APP_MCP_TOKEN',
    variable: 'export APP_MCP_TOKEN=agt_x',
  })
})
