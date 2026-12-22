import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { Link, MemoryRouter, Route, Routes } from 'react-router'
import '@/index.css'
import { ActionMenu } from '@/components/action-menu'
import { CacheProvider } from '@/components/cache-provider'
import { DialogButton } from '@/components/dialog-button'
import { DialogHost } from '@/components/dialog-host'
import { FormDialog } from '@/components/form-dialog'
import { InputActionForm } from '@/components/input-action-form'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { SessionGate } from '@/components/session-gate'
import { TextField } from '@/components/text-field'
import { Button } from '@/components/ui/button'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import { MAIN_ID } from '@/lib/focus'
import type { DialogControl } from '@/hooks/use-action-preview'

/** Every button here has `confirm="when-needed"`, which no page of the template uses. Served only by the test server. */

const userId = '0199a000-0000-7000-8000-00000000000b'

const asUser = (name: string) => ({ name, issuer: 'https://id.example.com', subject: name })

const grant = (role: 'viewer' | 'member', done: string) => (control: DialogControl) => (
  <PreviewConfirmDialog control={control} action="grant_role" input={{ userId, role }} title={`Grant ${role}`} done={done} confirm="when-needed" />
)

function Buttons() {
  return (
    <div className="flex flex-col items-start gap-4 p-6">
      <h1>Buttons</h1>
      <DialogButton dialog={grant('viewer', 'Viewer granted')}>Grant viewer</DialogButton>
      <DialogButton dialog={grant('viewer', 'Viewer granted too')}>Grant viewer too</DialogButton>
      <DialogButton
        dialog={(control) => (
          <PreviewConfirmDialog
            control={control}
            action="revoke_role"
            input={{ userId, role: 'viewer' }}
            title="Revoke viewer"
            done="Viewer revoked"
            destructive
            confirm="when-needed"
          />
        )}
      >
        Revoke viewer
      </DialogButton>
      <ActionMenu label="Actions for bob" items={[{ label: 'Grant member', dialog: grant('member', 'Member granted') }]} />
      <InputActionForm
        action="register_user"
        label="New user"
        submitLabel="Add"
        title="Add user"
        done="User added"
        field="name"
        toInput={asUser}
        confirm="when-needed"
      />
      <FormDialog
        action="register_user"
        title="Register user"
        done="User registered"
        initial={{ name: '' }}
        toInput={({ name }) => (name.trim() ? asUser(name) : null)}
        trigger={<Button>Open form</Button>}
        confirm="when-needed"
      >
        {({ values, set, errors }) => (
          <TextField label="Name" value={values.name} onChange={(name) => set({ name })} error={errors.name} />
        )}
      </FormDialog>
      <InputActionForm
        action="register_user"
        label="Risky user"
        submitLabel="Risk it"
        title="Add risky user"
        done="Risky user added"
        field="name"
        toInput={asUser}
        destructive
        confirm="when-needed"
      />
      <FormDialog
        action="register_user"
        title="Register risky user"
        done="Risky user registered"
        initial={{ name: 'Alpha' }}
        toInput={({ name }) => asUser(name)}
        trigger={<Button>Open risky form</Button>}
        destructive
        confirm="when-needed"
      >
        {({ values, set }) => <TextField label="Name" value={values.name} onChange={(name) => set({ name })} />}
      </FormDialog>
      <Link to="/other">Other page</Link>
    </div>
  )
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <CacheProvider>
      <TooltipProvider>
        <SessionGate>
          <MemoryRouter>
            <main id={MAIN_ID} tabIndex={-1}>
              <DialogHost>
                <Routes>
                  <Route index element={<Buttons />} />
                  <Route path="other" element={<h1>Other</h1>} />
                </Routes>
              </DialogHost>
            </main>
          </MemoryRouter>
          <Toaster />
        </SessionGate>
      </TooltipProvider>
    </CacheProvider>
  </StrictMode>,
)
