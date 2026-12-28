import { CopyField } from '@/components/copy-field'
import { ShownOnceDialog } from '@/components/shown-once-dialog'
import { claudeCommand, claudeRemoveCommand, codexCommands } from '@/lib/agent-commands'

export type NewAgent = { name: string; token: string }

/** Shows a new agent's token, and what to run to connect it. The server never returns the token again. */
export function AgentTokenDialog({ agent, onClose }: { agent: NewAgent | null; onClose: () => void }) {
  return (
    <ShownOnceDialog
      value={agent}
      title="Connect your agent"
      description="Shown only now. If you lose it, disconnect the agent and connect it again. Whoever has the token can do what you allowed this agent."
      onClose={onClose}
    >
      {({ token }) => {
        const codex = codexCommands(window.location.origin, token)
        return (
          <div className="flex min-w-0 flex-col gap-4">
            <CopyField
              label="Claude Code"
              hint={`Run this once in your project. Connected before? Run "${claudeRemoveCommand}" first.`}
              value={claudeCommand(window.location.origin, token)}
            />
            <CopyField label="Codex" hint="Run this once." value={codex.add} />
            <CopyField label="Codex token" hint="Codex reads this each time it starts, so put it in your shell profile." value={codex.variable} />
            <CopyField label="Token" hint="For any other agent, as a bearer token." value={token} />
          </div>
        )
      }}
    </ShownOnceDialog>
  )
}
