import { ArchiveIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'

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
