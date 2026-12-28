import { CopyField } from '@/components/copy-field'
import { ShownOnceDialog } from '@/components/shown-once-dialog'

type Props = {
  /** The signing secret to show, or null when there is none. Held only in the caller's state. */
  secret: string | null
  onClose: () => void
}

/** Shows a new webhook's secret, which the server never returns again. */
export function WebhookSecretDialog({ secret, onClose }: Props) {
  return (
    <ShownOnceDialog
      value={secret}
      title="Webhook signing secret"
      description="The receiver needs this to check signatures. It is shown only now. If you lose it, delete the webhook and create it again."
      onClose={onClose}
    >
      {(text) => <CopyField label="Signing secret" hideLabel value={text} />}
    </ShownOnceDialog>
  )
}
