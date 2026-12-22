import { cn } from 'cn'
import { Tooltip, TooltipContent, TooltipTrigger } from '@/components/ui/tooltip'

/**
 * Text cut off at the width of `className` (`max-w-64` by default), with the whole of it in a tooltip. It takes focus,
 * so the keyboard reaches the tooltip too.
 */
export function TruncatedText({ children, className }: { children: string; className?: string }) {
  return (
    <Tooltip>
      <TooltipTrigger asChild>
        <span className={cn('block max-w-64 truncate rounded-sm', className)} tabIndex={0}>
          {children}
        </span>
      </TooltipTrigger>
      <TooltipContent className="break-all">{children}</TooltipContent>
    </Tooltip>
  )
}
