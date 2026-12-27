import { useState, type FormEvent } from 'react'
import { useMutation } from '@tanstack/react-query'
import { BoxIcon } from 'lucide-react'
import { PendingButton } from '@/components/pending-button'
import { ProblemAlert } from '@/components/problem-alert'
import { TextField } from '@/components/text-field'
import { Alert, AlertTitle } from '@/components/ui/alert'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Checkbox } from '@/components/ui/checkbox'
import { Label } from '@/components/ui/label'
import { usePageTitle } from '@/hooks/use-page-title'
import { fieldErrors } from '@/lib/problem'
import { roleNames, type Role } from '@/lib/roles'
import { devSignIn } from './sign-in'

const allRoles = Object.keys(roleNames) as Role[]

/** Signs in as anyone, without a password. Only Vite's development server has this page; see `main.tsx`. */
export default function DevSignInPage() {
  usePageTitle('Dev sign-in')
  const [username, setUsername] = useState('admin')
  const [keepRoles, setKeepRoles] = useState(true)
  const [roles, setRoles] = useState<Role[]>(['admin'])
  const signIn = useMutation({
    mutationFn: (name: string) => devSignIn(name, keepRoles ? undefined : roles, new URLSearchParams(window.location.search).get('returnUrl') ?? '/'),
    onSuccess: (result) => {
      // Loads the app again, as after a real provider.
      if ('data' in result) window.location.assign(result.data.returnUrl)
    },
  })
  const problem = signIn.data && 'problem' in signIn.data ? signIn.data.problem : undefined
  const refused = problem && fieldErrors(problem).username
  // The answer is about the name that was sent, not about one typed since.
  const usernameError = signIn.variables === username ? refused : undefined

  function submit(event: FormEvent) {
    event.preventDefault()
    signIn.mutate(username)
  }

  return (
    <div className="flex min-h-svh flex-col items-center justify-center gap-6 p-6">
      <header className="flex items-center gap-2 text-sm font-semibold">
        <BoxIcon aria-hidden className="size-4 text-primary" />
        AppTemplate
      </header>
      <main className="w-full max-w-sm">
        <Card>
          <CardHeader>
            <CardTitle>
              <h1>Dev sign-in</h1>
            </CardTitle>
            <CardDescription>No password: development only.</CardDescription>
          </CardHeader>
          <CardContent>
            <form onSubmit={submit} className="flex flex-col gap-4">
              {problem && !refused && <ProblemAlert problem={problem} />}
              {signIn.error && (
                <Alert variant="destructive">
                  <AlertTitle>{signIn.error.message}</AlertTitle>
                </Alert>
              )}
              <TextField label="Username" value={username} onChange={setUsername} error={usernameError} autoFocus autoComplete="off" />
              <div className="flex flex-col gap-1">
                <Label className="font-normal">
                  <Checkbox checked={keepRoles} onCheckedChange={(on) => setKeepRoles(on === true)} aria-describedby="keep-roles-note" />
                  Keep the roles this user has
                </Label>
                <p id="keep-roles-note" className="text-sm text-muted-foreground">
                  A new user becomes an administrator.
                </p>
              </div>
              {!keepRoles && (
                <fieldset>
                  <legend className="mb-2 font-medium">Roles</legend>
                  <div className="flex flex-wrap gap-x-4 gap-y-2">
                    {allRoles.map((role) => (
                      <Label key={role} className="font-normal">
                        <Checkbox
                          checked={roles.includes(role)}
                          onCheckedChange={(on) => setRoles((now) => (on === true ? [...now, role] : now.filter((r) => r !== role)))}
                        />
                        {roleNames[role]}
                      </Label>
                    ))}
                  </div>
                </fieldset>
              )}
              {/* Stays pending after a success, until the browser has left. */}
              <PendingButton type="submit" pending={signIn.isPending || (signIn.isSuccess && !problem)}>
                Sign in
              </PendingButton>
            </form>
          </CardContent>
        </Card>
      </main>
    </div>
  )
}
