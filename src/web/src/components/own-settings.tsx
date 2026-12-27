import { useId } from 'react'
import { useQuery } from '@tanstack/react-query'
import { settingsOf } from '@/api/queries'
import { ActionMenu } from '@/components/action-menu'
import { useCan } from '@/lib/session-context'
import { changeSettingItem, resetSettingItem, withUnit } from '@/lib/setting-items'

/** The settings one record can have values of its own for, beside it on its own page: its own value, or the standard one. */
export function OwnSettings({ level, scopeId, name }: { level: string; scopeId: string; name: string }) {
  const heading = useId()
  const settings = useQuery({ ...settingsOf(level, scopeId), enabled: useCan()('settings.read') })
  const own = settings.data?.filter((setting) => setting.levels.includes(level)) ?? []
  if (own.length === 0) return null
  const scope = { level, scopeId, name }

  return (
    <section aria-labelledby={heading} className="flex min-w-0 flex-col gap-4 rounded-lg border p-4">
      <h2 id={heading} className="font-medium">
        Settings
      </h2>
      <ul className="flex flex-col gap-3 text-sm">
        {own.map((setting) => {
          const isOwn = setting.inForce.level === level
          return (
            <li key={setting.name} className="flex items-start justify-between gap-2">
              <div className="min-w-0 wrap-anywhere">
                <p>{setting.label}</p>
                <p className="text-muted-foreground">
                  {withUnit(setting.inForce.value, setting.unit)}, {isOwn ? 'its own value' : 'the standard value'}
                </p>
              </div>
              {setting.canChange.scope === true && (
                <ActionMenu
                  label={`Actions for ${setting.label}`}
                  items={[changeSettingItem(setting, { scope, current: setting.inForce.value }), isOwn && resetSettingItem(setting, scope)]}
                />
              )}
            </li>
          )
        })}
      </ul>
    </section>
  )
}
