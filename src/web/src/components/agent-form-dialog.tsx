import { useId } from 'react'
import { useQuery } from '@tanstack/react-query'
import type { QueryResult } from '@/api/actions'
import { agentPermissions } from '@/api/queries'
import type { NewAgent } from '@/components/agent-token-dialog'
import { DateField } from '@/components/date-field'
import { FormDialog, type FormFields } from '@/components/form-dialog'
import { Loading, QueryError } from '@/components/load-state'
import { TextField } from '@/components/text-field'
import { Label } from '@/components/ui/label'
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group'
import type { DialogControl } from '@/hooks/use-action-preview'
import { areasOf, initialLevels, levelsOf, permissionsOf, type Area, type Level } from '@/lib/agent-areas'
import { addDays, today } from '@/lib/app-time'

export type Agent = QueryResult<'list_agent_connections'>['items'][number]

/** How long a new agent works, unless the user chooses another day. */
const DAYS = 90

const noAreas: Area[] = []

/** The areas in which the signed-in user can allow an agent something, once they are known. */
function useAreas() {
  const query = useQuery(agentPermissions)
  return { query, areas: query.data ? areasOf(query.data) : noAreas }
}

type NewValues = { name: string; lastDay: string; chosen: Record<string, Level> }

/** Connects an agent: its name, what it may do and its last day. */
export function ConnectAgentDialog({ onConnected, control }: { onConnected: (agent: NewAgent) => void; control: DialogControl }) {
  const { query, areas } = useAreas()
  const levels = (chosen: NewValues['chosen']) => ({ ...initialLevels(areas), ...chosen })
  const initial: NewValues = { name: '', lastDay: addDays(today(), DAYS), chosen: {} }

  return (
    <FormDialog
      control={control}
      action="create_agent_connection"
      title="Connect agent"
      done="Agent connected"
      description="The agent works as you, and never does more than you may do yourself"
      initial={initial}
      toInput={({ name, lastDay, chosen }) => {
        const permissions = permissionsOf(levels(chosen), areas)
        return name.trim() && lastDay && permissions.length > 0 ? { name, permissions, lastDay } : null
      }}
      onExecuted={(response) => onConnected((response as { result: NewAgent }).result)}
    >
      {({ values, set, errors }) => (
        <>
          <NameField value={values.name} onChange={(name) => set({ name })} error={errors.name} />
          <LevelFields query={query} areas={areas} levels={levels(values.chosen)} error={errors.permissions} set={set} chosen={values.chosen} />
          <DateField
            label="Last day"
            hint="At most a year from now. After it, connect the agent again."
            value={values.lastDay}
            onChange={(lastDay) => set({ lastDay })}
            error={errors.lastDay}
          />
        </>
      )}
    </FormDialog>
  )
}

/** Changes an agent's name and what it may do, from its next call. */
export function EditAgentDialog({ agent, control }: { agent: Agent; control: DialogControl }) {
  const { query, areas } = useAreas()
  const held = levelsOf(agent.permissions, areas)
  const levels = (chosen: Record<string, Level>) => ({ ...held, ...chosen })
  const initial: Omit<NewValues, 'lastDay'> = { name: agent.name, chosen: {} }

  return (
    <FormDialog
      control={control}
      action="update_agent_connection"
      title={`Edit ${agent.name}`}
      done="Agent changed"
      description="Its token stays the same"
      initial={initial}
      toInput={({ name, chosen }) => {
        const permissions = permissionsOf(levels(chosen), areas, agent.permissions)
        return name.trim() && permissions.length > 0 ? { connectionId: agent.id, name, permissions } : null
      }}
    >
      {({ values, set, errors }) => (
        <>
          <NameField value={values.name} onChange={(name) => set({ name })} error={errors.name} />
          <LevelFields
            query={query}
            areas={areas}
            levels={levels(values.chosen)}
            held={held}
            error={errors.permissions}
            set={set}
            chosen={values.chosen}
          />
        </>
      )}
    </FormDialog>
  )
}

function NameField(props: { value: string; onChange: (value: string) => void; error?: string }) {
  return <TextField label="Name" placeholder="Claude Code on my laptop" hint="Others see this name in history." {...props} />
}

type LevelProps = {
  query: ReturnType<typeof useAreas>['query']
  areas: Area[]
  levels: Record<string, Level>
  /** What an agent that exists has now. */
  held?: Record<string, Level>
  chosen: Record<string, Level>
  error?: string
  set: FormFields<{ chosen: Record<string, Level> }>['set']
}

/** One level per area. The Api limits an agent by its user's roles too, on every call. */
function LevelFields({ query, areas, levels, held, chosen, error, set }: LevelProps) {
  const id = useId()
  return (
    <fieldset className="flex min-w-0 flex-col gap-3" aria-describedby={error && `${id}-error`}>
      <legend className="mb-2 font-medium">What it may do</legend>
      {!query.data ? (
        query.error ? (
          <QueryError error={query.error} onRetry={query.refetch} />
        ) : (
          <Loading />
        )
      ) : (
        areas.map((area) => (
          <AreaField
            key={area.id}
            area={area}
            level={levels[area.id]}
            partial={held?.[area.id] === 'kept'}
            onChange={(level) => set({ chosen: { ...chosen, [area.id]: level } }, 'permissions')}
          />
        ))
      )}
      {error && (
        <p id={`${id}-error`} className="text-sm text-destructive">
          {error}
        </p>
      )}
    </fieldset>
  )
}

function AreaField({ area, level, partial, onChange }: { area: Area; level: Level; partial: boolean; onChange: (level: Level) => void }) {
  const id = useId()
  const reads = area.levels[0].level === 'read'
  const options: { value: Level; label: string }[] = [
    { value: 'none', label: 'None' },
    ...area.levels.map((l) => ({ value: l.level, label: l.level === 'read' ? 'Read' : reads ? 'Read and change' : 'Change' })),
  ]
  // Only for an agent that has a part of what a level holds, such as one connected through the Api.
  if (partial) options.push({ value: 'kept', label: 'As it is now' })

  return (
    <div className="flex flex-col gap-1.5 sm:flex-row sm:items-center sm:gap-4">
      <span id={id} className="text-sm sm:w-40 sm:shrink-0">
        {area.label}
      </span>
      <RadioGroup
        aria-labelledby={id}
        className="flex w-auto flex-wrap gap-x-4 gap-y-2"
        value={level}
        onValueChange={(value) => onChange(value as Level)}
      >
        {options.map((option) => (
          <Label key={option.value} className="font-normal">
            <RadioGroupItem value={option.value} />
            {option.label}
          </Label>
        ))}
      </RadioGroup>
    </div>
  )
}
