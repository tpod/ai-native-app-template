import { Hint } from '@/components/hint'
import { formatExactMoment } from '@/lib/app-time'
import { relativeTime } from '@/lib/relative-time'

/** "2 minutes ago", with the exact time in a tooltip. It takes focus, so the keyboard reaches the tooltip too. */
export function RelativeTime({ iso, now }: { iso: string; now?: number }) {
  return (
    <Hint text={formatExactMoment(iso)}>
      <time dateTime={iso} tabIndex={0} className="rounded-sm underline decoration-dotted underline-offset-4">
        {relativeTime(iso, now)}
      </time>
    </Hint>
  )
}
