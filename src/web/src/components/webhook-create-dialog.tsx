import { useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { runQuery } from '@/api/actions'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { ProblemAlert } from '@/components/problem-alert'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle, DialogTrigger } from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

type Props = { onCreated: (secret: string) => void }

/** Collects a webhook's URL and events, then hands them to PreviewConfirmDialog. Cleared only once it is created. */
export function WebhookCreateDialog({ onCreated }: Props) {
  const [open, setOpen] = useState(false)
  const [url, setUrl] = useState('')
  const [every, setEvery] = useState(true)
  const [names, setNames] = useState<string[]>([])
  const events = useQuery({
    queryKey: ['webhook-events'],
    queryFn: () => runQuery('list_webhook_events', {}),
    enabled: open,
  })

  const toggle = (name: string, on: boolean) => setNames((all) => (on ? [...all, name] : all.filter((n) => n !== name)))

  const handleExecuted = (response: unknown) => {
    onCreated((response as { result: { secret: string } }).result.secret)
    setOpen(false)
    setUrl('')
    setEvery(true)
    setNames([])
  }

  return (
    <Dialog open={open} onOpenChange={setOpen}>
      <DialogTrigger asChild>
        <Button>New webhook</Button>
      </DialogTrigger>
      <DialogContent className="max-h-[calc(100%-2rem)] overflow-y-auto sm:max-w-lg">
        <DialogHeader>
          <DialogTitle>New webhook</DialogTitle>
          <DialogDescription>Each chosen event is posted to the URL as signed JSON. The operator must have allowed the URL's host.</DialogDescription>
        </DialogHeader>
        <form className="flex flex-col gap-4" onSubmit={(e: FormEvent) => e.preventDefault()}>
          <div className="flex flex-col gap-1.5">
            <Label htmlFor="webhook-url">URL</Label>
            <Input id="webhook-url" value={url} placeholder="https://hooks.example.com/path" onChange={(e) => setUrl(e.target.value)} />
          </div>
          <fieldset className="flex flex-col gap-2">
            <legend className="mb-2 font-medium">Events</legend>
            <Label>
              <Checkbox checked={every} onCheckedChange={(on) => setEvery(on === true)} />
              Every event
            </Label>
            {!every &&
              (events.error ? (
                <p className="text-destructive">{events.error.message}</p>
              ) : events.isPending ? (
                <p className="text-muted-foreground">Loading…</p>
              ) : 'problem' in events.data ? (
                <ProblemAlert problem={events.data.problem} />
              ) : (
                events.data.data.map((name) => (
                  <Label key={name} className="font-mono font-normal">
                    <Checkbox checked={names.includes(name)} onCheckedChange={(on) => toggle(name, on === true)} />
                    {name}
                  </Label>
                ))
              ))}
          </fieldset>
          <PreviewConfirmDialog
            action="create_webhook_subscription"
            input={{ url, events: every ? ['*'] : names }}
            title="Create webhook"
            trigger={
              <Button type="submit" disabled={url.trim() === '' || (!every && names.length === 0)}>
                Review
              </Button>
            }
            onExecuted={handleExecuted}
          />
        </form>
      </DialogContent>
    </Dialog>
  )
}
