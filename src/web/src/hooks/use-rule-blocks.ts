import { useQuery } from '@tanstack/react-query'
import { rulesNow } from '@/api/queries'
import { useCan } from '@/lib/session-context'

/**
 * Why a hard business rule blocks an action on this record now, by the action's name. Empty without a `subject`, until
 * the answer is there, and for a user who may not read rules: the preview still refuses what is not allowed.
 */
export function useRuleBlocks(subject?: { type: string; id: string }): Partial<Record<string, string>> {
  const can = useCan()
  const { data } = useQuery({ ...rulesNow(subject?.type ?? '', subject?.id ?? ''), enabled: !!subject && can('rules.read') })
  return Object.fromEntries(
    data?.actions.flatMap(({ action, rules }) => {
      const broken = rules.find(({ strength, state }) => strength === 'hard' && state === 'broken')
      return broken ? [[action, broken.message ?? broken.statement]] : []
    }) ?? [],
  )
}
