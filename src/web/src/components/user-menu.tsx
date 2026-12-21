import { useMutation } from '@tanstack/react-query'
import { ChevronsUpDownIcon, LogOutIcon } from 'lucide-react'
import { useTheme } from 'next-themes'
import { toast } from 'sonner'
import { signOut } from '@/api/session'
import { Avatar, AvatarFallback } from '@/components/ui/avatar'
import { Badge } from '@/components/ui/badge'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuRadioGroup,
  DropdownMenuRadioItem,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { SidebarMenu, SidebarMenuButton, SidebarMenuItem } from '@/components/ui/sidebar'
import { roleNames } from '@/lib/roles'
import { useSession } from '@/lib/session-context'

/** Who is signed in, the theme, and the way out. */
export function UserMenu() {
  const { provider, user } = useSession()
  const { theme, setTheme } = useTheme()
  const leave = useMutation({ mutationFn: signOut, onError: (error) => toast.error(error.message) })
  const roles = user.roles.map((role) => roleNames[role]).join(', ') || 'No role'

  return (
    <SidebarMenu>
      <SidebarMenuItem>
        {/* A modal menu hides the page from screen readers, but leaves its links focusable. */}
        <DropdownMenu modal={false}>
          <DropdownMenuTrigger asChild>
            <SidebarMenuButton size="lg" title={user.name}>
              <Avatar aria-hidden>
                <AvatarFallback>{[...user.name][0]?.toUpperCase()}</AvatarFallback>
              </Avatar>
              <span className="grid min-w-0 flex-1 leading-tight">
                <span className="truncate font-medium">
                  <span className="sr-only">Account: </span>
                  {user.name}
                </span>
                <span className="truncate text-xs text-muted-foreground">{roles}</span>
              </span>
              <ChevronsUpDownIcon className="ml-auto" />
            </SidebarMenuButton>
          </DropdownMenuTrigger>
          <DropdownMenuContent side="top" align="start" className="min-w-56">
            {provider === 'dev' && (
              <>
                <DropdownMenuLabel>
                  <Badge variant="outline">Dev sign-in</Badge>
                </DropdownMenuLabel>
                <DropdownMenuSeparator />
              </>
            )}
            <DropdownMenuGroup>
              <DropdownMenuLabel>Theme</DropdownMenuLabel>
              <DropdownMenuRadioGroup aria-label="Theme" value={theme} onValueChange={setTheme}>
                <DropdownMenuRadioItem value="system">System</DropdownMenuRadioItem>
                <DropdownMenuRadioItem value="light">Light</DropdownMenuRadioItem>
                <DropdownMenuRadioItem value="dark">Dark</DropdownMenuRadioItem>
              </DropdownMenuRadioGroup>
            </DropdownMenuGroup>
            <DropdownMenuSeparator />
            <DropdownMenuItem disabled={leave.isPending} onSelect={() => leave.mutate()}>
              <LogOutIcon />
              Sign out
            </DropdownMenuItem>
          </DropdownMenuContent>
        </DropdownMenu>
      </SidebarMenuItem>
    </SidebarMenu>
  )
}
