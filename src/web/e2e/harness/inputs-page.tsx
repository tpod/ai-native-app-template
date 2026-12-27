import { StrictMode, useState } from 'react'
import { createRoot } from 'react-dom/client'
import { MemoryRouter } from 'react-router'
import '@/index.css'
import { userList } from '@/api/queries'
import { AmountField } from '@/components/amount-field'
import { CacheProvider } from '@/components/cache-provider'
import { CheckboxField } from '@/components/checkbox-field'
import { ChoiceField } from '@/components/choice-field'
import { DateField } from '@/components/date-field'
import { DateTimeField } from '@/components/date-time-field'
import { FormDialog } from '@/components/form-dialog'
import { RecordPicker, type Picked } from '@/components/record-picker'
import { SessionGate } from '@/components/session-gate'
import { TextAreaField } from '@/components/text-area-field'
import { Button } from '@/components/ui/button'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import { toAmount } from '@/lib/amount'
import { toMoment } from '@/lib/app-time'
import { ThemeProvider } from 'next-themes'

/** Every input, also those that no page of the template uses yet. Served only by the test server. */

const colours = [
  { value: 'red', label: 'Red' },
  { value: 'deep_blue', label: 'Deep blue' },
] as const

const roles = [
  { value: 'viewer', label: 'Viewer' },
  { value: 'member', label: 'Member' },
] as const

type Values = { notes: string; colour: 'red' | 'deep_blue' | ''; agreed: boolean; day: string; at: string; cost: string }

function Inputs() {
  const [values, setValues] = useState<Values>({ notes: '', colour: '', agreed: false, day: '', at: '', cost: '' })
  const set = (change: Partial<Values>) => setValues((current) => ({ ...current, ...change }))
  const amount = toAmount(values.cost)
  return (
    <main className="flex flex-col items-start gap-4 p-6">
      <h1>Inputs</h1>
      <TextAreaField label="Notes" value={values.notes} onChange={(notes) => set({ notes })} />
      <ChoiceField label="Colour" value={values.colour} onChange={(colour) => set({ colour })} options={colours} />
      <CheckboxField label="Agreed" hint="Ask them first." value={values.agreed} onChange={(agreed) => set({ agreed })} />
      <DateField label="Day" value={values.day} onChange={(day) => set({ day })} />
      <DateTimeField label="Visit" value={values.at} onChange={(at) => set({ at })} />
      <AmountField
        label="Cost"
        value={values.cost}
        onChange={(cost) => set({ cost })}
        error={values.cost && amount === null ? 'Enter an amount, such as 1,250.50.' : undefined}
      />
      <pre data-testid="values" className="whitespace-pre-wrap wrap-anywhere">{JSON.stringify({ ...values, at: toMoment(values.at), cost: amount })}</pre>
      <FormDialog
        action="grant_role"
        title="Grant a role"
        done="Role granted"
        initial={{ user: null as Picked | null, role: '' as 'viewer' | 'member' | '' }}
        toInput={({ user, role }) => (user && role ? { userId: user.id, role } : null)}
        trigger={<Button>Open form</Button>}
      >
        {({ values: form, set: change, errors }) => (
          <>
            <RecordPicker
              label="User"
              list={userList}
              noun="users"
              describe={(user) => ({ label: user.name, detail: user.roles.join(', ') })}
              value={form.user}
              onChange={(user) => change({ user }, 'userId')}
              error={errors.userId}
            />
            <ChoiceField label="Role" value={form.role} onChange={(role) => change({ role })} options={roles} error={errors.role} />
          </>
        )}
      </FormDialog>
    </main>
  )
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    {/* As in main.tsx, which says why the script is marked as data. */}
    <ThemeProvider attribute="class" defaultTheme="system" enableSystem scriptProps={{ type: 'application/json' }}>
      <CacheProvider>
        <TooltipProvider>
          <SessionGate>
            <MemoryRouter>
              <Inputs />
            </MemoryRouter>
            <Toaster />
          </SessionGate>
        </TooltipProvider>
      </CacheProvider>
    </ThemeProvider>
  </StrictMode>,
)
