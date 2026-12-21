import { ArchiveIcon, PencilIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import { FormDialog } from '@/components/form-dialog'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { TextField } from '@/components/text-field'

/** The menu entry that renames a project, starting with its current name. */
export function renameItem(project: { id: string; name: string }): MenuItem {
  return {
    label: 'Rename',
    icon: PencilIcon,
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

/** The menu entry that archives a project, on the list and on the project's own page. */
export function archiveItem(project: { id: string; name: string }): MenuItem {
  return {
    label: 'Archive',
    icon: ArchiveIcon,
    destructive: true,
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
