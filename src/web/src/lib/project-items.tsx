import { ArchiveIcon, PencilIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import { FormDialog } from '@/components/form-dialog'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { TextField } from '@/components/text-field'
import { changeSettingItem, resetSettingItem } from '@/lib/setting-items'

type Named = { id: string; name: string; status: 'active' | 'archived' }

const archived = ({ status }: Named) => status === 'archived' && 'This project is archived.'

/** The menu entry that renames a project, starting with its current name. */
export function renameItem(project: Named): MenuItem {
  return {
    label: 'Rename',
    icon: PencilIcon,
    action: 'rename_project',
    blocked: archived(project),
    dialog: (control) => (
      <FormDialog
        control={control}
        action="rename_project"
        title={`Rename ${project.name}`}
        done="Project renamed"
        initial={{ name: project.name }}
        toInput={({ name }) => (name.trim() ? { projectId: project.id, name } : null)}
      >
        {({ values, set, errors }) => (
          <TextField label="Name" value={values.name} onChange={(name) => set({ name })} error={errors.name} />
        )}
      </FormDialog>
    ),
  }
}

/** The setting a project can have its own value of. Its standard value is on the settings page. */
export const openTaskLimit = { name: 'project.open_task_limit', label: 'open-task limit', unit: 'tasks' }

/** The menu entry that gives a project its own open-task limit, which wins over the standard one. */
export function openTaskLimitItem(project: Named): MenuItem {
  return changeSettingItem(openTaskLimit, { scope: { level: 'project', scopeId: project.id, name: project.name }, label: 'Open-task limit' })
}

/** The menu entry that makes a project follow the standard open-task limit again. */
export function standardOpenTaskLimitItem(project: Named): MenuItem {
  return resetSettingItem(openTaskLimit, { level: 'project', scopeId: project.id, name: project.name }, 'Use the standard open-task limit')
}

/** The menu entry that archives a project, on the list and on the project's own page. */
export function archiveItem(project: Named): MenuItem {
  return {
    label: 'Archive',
    icon: ArchiveIcon,
    destructive: true,
    action: 'archive_project',
    blocked: archived(project),
    dialog: (control) => (
      <PreviewConfirmDialog
        control={control}
        action="archive_project"
        input={{ projectId: project.id }}
        title={`Archive ${project.name}`}
        done="Project archived"
        destructive
      />
    ),
  }
}
