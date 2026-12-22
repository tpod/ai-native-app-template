import { useQuery } from '@tanstack/react-query'
import { webhookEvents } from '@/api/queries'
import { FormDialog, type FormFields } from '@/components/form-dialog'
import { Loading, QueryError } from '@/components/load-state'
import { TextField } from '@/components/text-field'
import { Checkbox } from '@/components/ui/checkbox'
import { Label } from '@/components/ui/label'
import type { DialogControl } from '@/hooks/use-action-preview'

type Props = { onCreated: (secret: string) => void; control: DialogControl }

type Values = { url: string; every: boolean; names: string[] }

const initial: Values = { url: '', every: true, names: [] }

/** Collects a webhook's URL and events, then previews and creates it, in one dialog. */
export function WebhookCreateDialog({ onCreated, control }: Props) {
  return (
    <FormDialog
      control={control}
      action="create_webhook_subscription"
      title="Create webhook"
      done="Webhook created"
      description="Each chosen event is posted to the URL as signed JSON. The operator must have allowed the URL's host."
      initial={initial}
      toInput={({ url, every, names }) =>
        url.trim() === '' || (!every && names.length === 0) ? null : { url, events: every ? ['*'] : names }
      }
      onExecuted={(response) => onCreated((response as { result: { secret: string } }).result.secret)}
    >
      {(fields) => <WebhookFields {...fields} />}
    </FormDialog>
  )
}

function WebhookFields({ values, set, errors }: FormFields<Values>) {
  // Only once the dialog is open, as these fields are.
  const events = useQuery(webhookEvents)
  const toggle = (name: string, on: boolean) =>
    set({ names: on ? [...values.names, name] : values.names.filter((n) => n !== name) }, 'events')

  return (
    <>
      <TextField
        label="URL"
        inputMode="url"
        placeholder="https://hooks.example.com/path"
        value={values.url}
        onChange={(url) => set({ url })}
        error={errors.url}
      />
      <fieldset className="flex flex-col gap-2">
        <legend className="mb-2 font-medium">Events</legend>
        <Label>
          <Checkbox
            checked={values.every}
            aria-invalid={errors.events ? true : undefined}
            aria-describedby={errors.events ? 'webhook-events-error' : undefined}
            onCheckedChange={(on) => set({ every: on === true }, 'events')}
          />
          Every event
        </Label>
        {!values.every &&
          (events.error ? (
            <QueryError error={events.error} onRetry={events.refetch} />
          ) : events.isPending ? (
            <Loading />
          ) : (
            events.data.map((name) => (
              <Label key={name} className="font-mono font-normal">
                <Checkbox checked={values.names.includes(name)} onCheckedChange={(on) => toggle(name, on === true)} />
                {name}
              </Label>
            ))
          ))}
        {errors.events && (
          <p id="webhook-events-error" className="text-sm text-destructive">
            {errors.events}
          </p>
        )}
      </fieldset>
    </>
  )
}
