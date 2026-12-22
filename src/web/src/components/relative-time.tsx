import { Hint } from '@/components/hint'
import { relativeTime } from '@/lib/relative-time'

/** "2 minutes ago", with the exact time in a tooltip. It takes focus, so the keyboard reaches the tooltip too. */
export function RelativeTime({ iso, now }: { iso: string; now?: number }) {
  return (
    <Hint text={new Date(iso).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'medium' })}>
      <time dateTime={iso} tabIndex={0} className="rounded-sm underline decoration-dotted underline-offset-4">
        {relativeTime(iso, now)}
      </time>
    </Hint>
  )
}
