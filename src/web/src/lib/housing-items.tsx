import { ArchiveIcon, PencilIcon } from 'lucide-react'
import type { MenuItem } from '@/components/action-menu'
import { FormDialog } from '@/components/form-dialog'
import { PreviewConfirmDialog } from '@/components/preview-confirm-dialog'
import { TextField } from '@/components/text-field'

type Named = { id: string; name: string; status: 'active' | 'archived' }

const archived = ({ status }: Named) => status === 'archived' && 'This building is archived.'

/** The menu entry that renames a building, starting with its current name. */
export function renameBuildingItem(building: Named): MenuItem {
  return {
    label: 'Rename',
    icon: PencilIcon,
    action: 'rename_building',
    blocked: archived(building),
    dialog: (control) => (
      <FormDialog
        control={control}
        action="rename_building"
        title={`Rename ${building.name}`}
        done="Building renamed"
        initial={{ name: building.name }}
        toInput={({ name }) => (name.trim() ? { buildingId: building.id, name } : null)}
      >
        {({ values, set, errors }) => (
          <TextField label="Name" value={values.name} onChange={(name) => set({ name })} error={errors.name} />
        )}
      </FormDialog>
    ),
  }
}

/** The menu entry that archives a building, on the list and on the building's own page. */
export function archiveBuildingItem(building: Named): MenuItem {
  return {
    label: 'Archive',
    icon: ArchiveIcon,
    destructive: true,
    action: 'archive_building',
    blocked: archived(building),
    dialog: (control) => (
      <PreviewConfirmDialog
        control={control}
        action="archive_building"
        input={{ buildingId: building.id }}
        title={`Archive ${building.name}`}
        done="Building archived"
        destructive
      />
    ),
  }
}
