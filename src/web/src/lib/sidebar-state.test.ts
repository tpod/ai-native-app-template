import { expect, it } from 'vitest'
import { sidebarWasOpen } from './sidebar-state'

it.each([
  ['', true],
  ['sidebar_state=true', true],
  ['theme=x; sidebar_state=false', false],
  ['other_sidebar_state=false', true],
])('sidebarWasOpen reads %j as %s', (cookies, open) => expect(sidebarWasOpen(cookies)).toBe(open))
