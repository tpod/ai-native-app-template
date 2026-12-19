import { useRef, useState } from 'react'
import { Button } from '@/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'
import { Input } from '@/components/ui/input'
import { recoverFocus } from '@/lib/focus'

type Props = {
  /** The signing secret to show, or null when there is none. Held only in the caller's state. */
  secret: string | null
  onClose: () => void
}

/** Shows a new webhook's secret, which the server never returns again. Only its own button closes it. */
export function WebhookSecretDialog({ secret, onClose }: Props) {
  return (
    <Dialog open={secret !== null}>
      <DialogContent
        className="sm:max-w-lg"
        showCloseButton={false}
        onEscapeKeyDown={(e) => e.preventDefault()}
        onInteractOutside={(e) => e.preventDefault()}
        // It has no trigger to return focus to.
        onCloseAutoFocus={() => queueMicrotask(() => recoverFocus(null))}
      >
        {secret !== null && <SecretBody secret={secret} onClose={onClose} />}
      </DialogContent>
    </Dialog>
  )
}

function SecretBody({ secret, onClose }: { secret: string; onClose: () => void }) {
  const input = useRef<HTMLInputElement>(null)
  const [copied, setCopied] = useState<'no' | 'yes' | 'failed'>('no')

  const copy = async () => {
    try {
      // Undefined on plain http away from localhost; that throws and lands below.
      await navigator.clipboard.writeText(secret)
      setCopied('yes')
    } catch {
      input.current?.select()
      setCopied('failed')
    }
  }

  return (
    <>
      <DialogHeader>
        <DialogTitle>Webhook signing secret</DialogTitle>
        <DialogDescription>
          The receiver needs this to check signatures. It is shown only now. If you lose it, delete the webhook and create it again.
        </DialogDescription>
      </DialogHeader>
      <div className="flex gap-2">
        <Input ref={input} readOnly value={secret} aria-label="Signing secret" className="font-mono" onFocus={(e) => e.target.select()} />
        <Button variant="outline" onClick={() => void copy()}>
          {copied === 'yes' ? 'Copied' : 'Copy'}
        </Button>
      </div>
      {copied === 'failed' && (
        <p role="status" className="text-destructive">
          The browser blocked copying. The secret is selected: copy it manually.
        </p>
      )}
      <DialogFooter>
        <Button onClick={onClose}>I have stored it</Button>
      </DialogFooter>
    </>
  )
}
