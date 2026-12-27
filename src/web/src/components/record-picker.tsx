import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { ChevronsUpDownIcon } from 'lucide-react'
import type { QueryInput } from '@/api/actions'
import type { PagedListDefinition } from '@/api/queries'
import { Field, type FieldProps } from '@/components/field'
import { QueryError } from '@/components/load-state'
import { Button } from '@/components/ui/button'
import { Command, CommandInput, CommandItem, CommandList } from '@/components/ui/command'
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover'
import { useSettled } from '@/hooks/use-settled'
import { MAX_SEARCH } from '@/lib/list-state'
import type { PagedQueryName, PagedRow } from '@/lib/paged-list'

/** A record that was picked: its id for the action, and its name for the reader. */
export type Picked = { id: string; label: string }

type Source<N extends PagedQueryName> = {
  /** The query to search, from `src/web/src/api`. Keep it at module scope. */
  list: PagedListDefinition<N>
  /** Plural, lower case: "No users match". */
  noun: string
  /** What names a row, and what tells two of the same name apart. */
  describe: (row: PagedRow<N>) => { label: string; detail?: string }
  /** The query's own filters, to offer only some records, such as those that are not archived. */
  only?: Partial<QueryInput<N>>
}

type Props<N extends PagedQueryName> = FieldProps &
  Source<N> & {
    value: Picked | null
    onChange: (value: Picked) => void
    placeholder?: string
  }

/** Few enough to read. Anybody else is found by searching. */
const SHOWN = 10

/** One record of a list that is too long to choose from by scrolling. The server searches it. */
export function RecordPicker<N extends PagedQueryName>({ label, error, hint, value, onChange, placeholder = 'Choose…', ...source }: Props<N>) {
  const [open, setOpen] = useState(false)
  return (
    <Field label={label} error={error} hint={hint}>
      {(control) => (
        // Modal, or a dialog around it would keep the list from scrolling.
        <Popover modal open={open} onOpenChange={setOpen}>
          <PopoverTrigger asChild>
            <Button {...control} type="button" variant="outline" role="combobox" aria-expanded={open} className="w-full max-w-xs justify-between font-normal">
              <span className="truncate">{value?.label ?? placeholder}</span>
              <ChevronsUpDownIcon className="opacity-50" aria-hidden />
            </Button>
          </PopoverTrigger>
          <PopoverContent align="start" className="w-(--radix-popover-trigger-width) min-w-64 p-0">
            <Search
              {...source}
              value={value}
              onPick={(picked) => {
                onChange(picked)
                setOpen(false)
              }}
            />
          </PopoverContent>
        </Popover>
      )}
    </Field>
  )
}

function Search<N extends PagedQueryName>({ list, noun, describe, only, value, onPick }: Source<N> & { value: Picked | null; onPick: (picked: Picked) => void }) {
  const [text, setText] = useState('')
  const [marked, setMarked] = useState('')
  const search = useSettled(text.trim())
  const answer = useQuery({
    ...list.page({ page: 1, pageSize: SHOWN, includeCounts: true, ...only, ...(search && { search }) }),
    // Choosing from a list is not opening it, so it is not kept for the next visit.
    meta: { viewed: false },
    placeholderData: keepPreviousData,
  })
  const rows = (answer.data?.items ?? []) as PagedRow<N>[]
  const total = answer.data?.total ?? 0
  // The rows still answer the search before this one. Choosing then would take someone the reader is not looking for.
  const pending = text.trim() !== search || answer.isPlaceholderData

  // The list marks nothing by itself when an answer replaces its rows, and Enter would then do nothing.
  const current = rows.some((row) => row.id === marked) ? marked : (rows[0]?.id ?? '')

  return (
    <Command shouldFilter={false} label={`Search ${noun}`} value={current} onValueChange={setMarked}>
      <CommandInput placeholder={`Search ${noun}…`} value={text} onValueChange={setText} maxLength={MAX_SEARCH} />
      <CommandList label={noun} aria-busy={pending} className="py-1 aria-busy:opacity-50">
        {rows.map((row) => {
          const { label, detail } = describe(row)
          return (
            <CommandItem key={row.id} value={row.id} data-checked={row.id === value?.id} onSelect={() => !pending && onPick({ id: row.id, label })}>
              <span className="flex min-w-0 flex-col">
                <span className="wrap-anywhere">{label}</span>
                {detail && <span className="text-xs wrap-anywhere text-muted-foreground">{detail}</span>}
              </span>
            </CommandItem>
          )
        })}
      </CommandList>
      {answer.error && !answer.data ? (
        <div className="p-2">
          <QueryError error={answer.error} onRetry={answer.refetch} />
        </div>
      ) : (
        <p role="status" className="px-3 pb-2 text-xs text-muted-foreground empty:hidden">
          {!answer.data ? 'Loading…' : pending ? 'Searching…' : total === 0 ? (search ? `No ${noun} match` : `No ${noun} yet`) : total > rows.length ? `${rows.length} of ${total}. Type to find others.` : ''}
        </p>
      )}
    </Command>
  )
}
