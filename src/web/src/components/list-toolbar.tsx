import { useId, type Ref } from 'react'
import { Columns3Icon, ListFilterIcon, XIcon } from 'lucide-react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Checkbox } from '@/components/ui/checkbox'
import {
  DropdownMenu,
  DropdownMenuCheckboxItem,
  DropdownMenuContent,
  DropdownMenuLabel,
  DropdownMenuTrigger,
} from '@/components/ui/dropdown-menu'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { Popover, PopoverContent, PopoverTrigger } from '@/components/ui/popover'
import { isFiltered, type FilterOption, type ListState } from '@/lib/list-state'

/** `count` comes from outside, so a list the server pages can pass the server's counts. */
export type ToolbarFilter = { id: string; label: string; options: (FilterOption & { count?: number })[] }

type Props = {
  searchLabel: string
  state: ListState
  set: (change: Partial<ListState>) => void
  reset: () => void
  filters: ToolbarFilter[]
  /** Which rows are shown, such as "2 of 3". Empty while that is not known. */
  summary: string
  /** The longest search the list accepts. */
  maxSearch?: number
  /** The columns that may be hidden. Without any, the column menu is left out. */
  columns: { id: string; label: string }[]
  hidden: string[]
  onHidden: (hidden: string[]) => void
  searchRef?: Ref<HTMLInputElement>
}

/** Search, filters, the column menu and how many rows are shown, above a list. */
export function ListToolbar({
  searchLabel,
  state,
  set,
  reset,
  filters,
  summary,
  maxSearch,
  columns,
  hidden,
  onHidden,
  searchRef,
}: Props) {
  return (
    <div className="flex flex-wrap items-center gap-2">
      <Input
        ref={searchRef}
        type="search"
        aria-label={searchLabel}
        placeholder={`${searchLabel}…`}
        className="w-full sm:max-w-64"
        maxLength={maxSearch}
        value={state.search}
        onChange={(e) => set({ search: e.target.value })}
      />
      {filters.map((filter) => (
        <FilterButton
          key={filter.id}
          filter={filter}
          chosen={state.filters[filter.id] ?? []}
          onChange={(values) => set({ filters: { ...state.filters, [filter.id]: values } })}
        />
      ))}
      {isFiltered(state) && (
        <Button variant="ghost" size="sm" onClick={reset}>
          <XIcon aria-hidden />
          Reset
        </Button>
      )}
      <div className="ml-auto flex items-center gap-2">
        <p role="status" className="text-sm text-muted-foreground tabular-nums">
          {summary}
        </p>
        {columns.length > 0 && (
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button variant="outline" size="sm">
                <Columns3Icon aria-hidden />
                Columns
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent align="end">
              <DropdownMenuLabel>Show columns</DropdownMenuLabel>
              {columns.map((column) => (
                <DropdownMenuCheckboxItem
                  key={column.id}
                  checked={!hidden.includes(column.id)}
                  // Stays open, so several columns can be switched in one go.
                  onSelect={(e) => e.preventDefault()}
                  onCheckedChange={(shownNow) =>
                    onHidden(shownNow ? hidden.filter((id) => id !== column.id) : [...hidden, column.id])
                  }
                >
                  {column.label}
                </DropdownMenuCheckboxItem>
              ))}
            </DropdownMenuContent>
          </DropdownMenu>
        )}
      </div>
    </div>
  )
}

function FilterButton({ filter, chosen, onChange }: { filter: ToolbarFilter; chosen: string[]; onChange: (values: string[]) => void }) {
  const id = useId()
  return (
    <Popover>
      <PopoverTrigger asChild>
        <Button variant="outline" size="sm" className="border-dashed">
          <ListFilterIcon aria-hidden />
          {filter.label}
          {chosen.length > 0 && (
            <Badge variant="secondary" className="rounded-sm px-1 font-normal">
              <span className="sr-only">, chosen: </span>
              {chosen.length}
            </Badge>
          )}
        </Button>
      </PopoverTrigger>
      <PopoverContent align="start" className="w-56 gap-1 p-1" aria-label={filter.label}>
        {filter.options.map((option) => {
          const optionId = `${id}-${option.value}`
          const checked = chosen.includes(option.value)
          return (
            <div key={option.value} className="flex min-h-11 items-center gap-2 rounded-md px-2 hover:bg-accent sm:min-h-9">
              <Checkbox
                id={optionId}
                checked={checked}
                onCheckedChange={(on) => onChange(on ? [...chosen, option.value] : chosen.filter((v) => v !== option.value))}
              />
              <Label htmlFor={optionId} className="flex flex-1 cursor-pointer items-center justify-between self-stretch font-normal">
                <span>{option.label}</span>{' '}
                {option.count !== undefined && <span className="text-muted-foreground tabular-nums">{option.count}</span>}
              </Label>
            </div>
          )
        })}
      </PopoverContent>
    </Popover>
  )
}
