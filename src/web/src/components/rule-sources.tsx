import type { components } from '@/api/schema'
import { sourceTypeLabels } from '@/lib/labels'

type Source = components['schemas']['RuleSource']

/** The weight is always shown next to the type, so an internal decision is never mistaken for law. */
const weightLabels: Record<Source['weight'], string> = {
  binding: 'binding',
  guiding: 'guidance',
  background: 'background',
}

/** Where a business rule comes from: each source with its type, weight and what it establishes. */
export function RuleSources({ sources }: { sources: Source[] }) {
  return (
    <ul className="flex flex-col gap-2">
      {sources.map((s) => (
        <li key={`${s.type}-${s.reference}-${s.establishes}`}>
          {s.link ? (
            <a href={s.link} target="_blank" rel="noreferrer" className="underline underline-offset-4">
              {s.reference}
            </a>
          ) : (
            s.reference
          )}
          <p className="text-xs text-muted-foreground">
            {sourceTypeLabels[s.type]}, {weightLabels[s.weight]}
          </p>
          <p className="text-xs text-muted-foreground">Covers: {s.establishes}</p>
        </li>
      ))}
    </ul>
  )
}
