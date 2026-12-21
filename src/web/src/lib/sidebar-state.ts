/** What shadcn's sidebar last wrote to its `sidebar_state` cookie; open when there is none. It does not read it itself. */
export function sidebarWasOpen(cookies: string): boolean {
  return !cookies.split('; ').includes('sidebar_state=false')
}
