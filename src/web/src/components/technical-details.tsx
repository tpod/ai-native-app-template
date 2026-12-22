import type { ReactNode } from 'react'

/** Folded away: ids, event names and payloads, for whoever looks into a problem. `children` are `<DetailRow>`s. */
export function TechnicalDetails({ children }: { children: ReactNode }) {
  return (
    <details className="text-xs">
      <summary className="w-fit cursor-pointer text-muted-foreground hover:text-foreground">Technical details</summary>
      <dl className="mt-2 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 font-mono">{children}</dl>
    </details>
  )
}

/** One label and its value, in a `<dl>` with two columns. */
export function DetailRow({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="contents">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="min-w-0 break-words">{children}</dd>
    </div>
  )
}
