import { useId } from 'react'
import { XIcon } from 'lucide-react'
import { DialogButton } from '@/components/dialog-button'
import type { RenderDialog } from '@/lib/dialog-host-context'

type Member = { id: string; name: string }

type Props = {
  title: string
  members: Member[]
  /** Said when there are none. */
  empty: string
  /** Leave it out when nobody can be added, now or by this user. */
  add?: { label: string; dialog: RenderDialog }
  remove?: (member: Member) => RenderDialog
}

/** The people of a record, beside it on its own page: a building's officers, or those who sign in for a contractor. */
export function MemberList({ title, members, empty, add, remove }: Props) {
  const heading = useId()
  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-4 rounded-lg border p-4">
      <div className="flex min-h-8 items-center justify-between gap-2">
        <h2 id={heading} className="font-medium">
          {title}
        </h2>
        {add && (
          <DialogButton variant="ghost" size="sm" aria-label={add.label} dialog={add.dialog}>
            Add
          </DialogButton>
        )}
      </div>
      {members.length === 0 ? (
        <p className="text-sm text-muted-foreground">{empty}</p>
      ) : (
        <ul className="flex flex-col gap-1 text-sm">
          {members.map((member) => (
            <li key={member.id} className="flex min-h-8 items-center justify-between gap-2">
              <span className="min-w-0 wrap-anywhere">{member.name}</span>
              {remove && (
                <DialogButton variant="ghost" size="icon-sm" aria-label={`Remove ${member.name}`} dialog={remove(member)}>
                  <XIcon aria-hidden />
                </DialogButton>
              )}
            </li>
          ))}
        </ul>
      )}
    </section>
  )
}
