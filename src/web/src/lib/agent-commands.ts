/** How to connect an agent to this app, from the page's own address: the web app and the Api share it. */

const NAME = 'app'
const VARIABLE = 'APP_MCP_TOKEN'

export const claudeCommand = (origin: string, token: string) =>
  `claude mcp add --transport http ${NAME} ${origin}/mcp --header "Authorization: Bearer ${token}"`

/** Claude Code refuses to add a name it already has, as after the last day of an earlier connection. */
export const claudeRemoveCommand = `claude mcp remove ${NAME}`

/** Codex keeps the name of a variable, and reads the token from it each time it starts. */
export const codexCommands = (origin: string, token: string) => ({
  add: `codex mcp add ${NAME} --url ${origin}/mcp --bearer-token-env-var ${VARIABLE}`,
  variable: `export ${VARIABLE}=${token}`,
})
