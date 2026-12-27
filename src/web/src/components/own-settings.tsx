import { useId } from 'react'
import { useQuery } from '@tanstack/react-query'
import { settingsOf } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import { QueryError } from '@/components/load-state'
import { historyItem } from '@/lib/history-item'
import { useCan } from '@/lib/session-context'
import { changeSettingItem, plannedText, resetSettingItem, withdrawItem, withUnit } from '@/lib/setting-items'

/** The settings one record can have values of its own for, beside it on its own page: its own value, or the standard one. */
export function OwnSettings({ level, scopeId, name }: { level: string; scopeId: string; name: string }) {
  const heading = useId()
  const can = useCan()
  const settings = useQuery({ ...settingsOf(level, scopeId), enabled: can('settings.read') })
  const own = settings.data?.filter((setting) => setting.levels.includes(level)) ?? []
  if (own.length === 0 && !settings.error) return null
  const scope = { level, scopeId, name }

  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-4 rounded-lg border p-4">
      <h2 id={heading} className="font-medium">
        Settings
      </h2>
      {settings.error && <QueryError error={settings.error} onRetry={settings.refetch} />}
      <ul className="flex flex-col gap-3 text-sm">
        {own.map((setting) => {
          const isOwn = setting.inForce.level === level
          const planned = setting.upcoming.filter((change) => change.level === level)
          const record = setting.records.find((r) => r.level === level)
          const change = setting.canChange.scope === true
          return (
            <li key={setting.name} className="flex items-start justify-between gap-2">
              <div className="min-w-0 wrap-anywhere">
                <p>{setting.label}</p>
                <p className="text-muted-foreground">
                  {withUnit(setting.inForce.value, setting.unit)}, {isOwn ? 'its own value' : 'the standard value'}
                </p>
                {planned.map((entry) => (
                  <p key={entry.entryId} className="text-muted-foreground">
                    {plannedText(entry, setting.unit)}
                  </p>
                ))}
              </div>
              <ActionMenu
                label={`Actions for ${setting.label}`}
                items={[
                  change && changeSettingItem(setting, { scope, current: setting.inForce.value }),
                  change && isOwn && resetSettingItem(setting, scope),
                  ...(change ? planned.map((entry) => withdrawItem(setting, entry)) : []),
                  !!record && historyItem({ aggregateType: 'SettingRecord', aggregateId: record.settingId, label: setting.label }, can),
                ]}
              />
            </li>
          )
        })}
      </ul>
    </section>
  )
}
