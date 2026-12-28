import { sentence } from '@/lib/labels'

export type RecordType = {
  label: string
  /** The same permission as the type's `[ReadPermission]` in the Api. */
  permission: string
  /** The record's own page, if it has one. */
  path?: (id: string) => string
}

/** Every type of record with a history, by its name in the Api. */
export const recordTypes: Record<string, RecordType> = {
  // example:start
  Building: { label: 'Building', permission: 'buildings.read', path: (id) => `/buildings/${id}` },
  Home: { label: 'Home', permission: 'homes.read', path: (id) => `/homes/${id}` },
  Repair: { label: 'Repair', permission: 'repairs.read', path: (id) => `/repairs/${id}` },
  Contractor: { label: 'Contractor', permission: 'contractors.read', path: (id) => `/contractors/${id}` },
  WorkOrder: { label: 'Job', permission: 'work_orders.read', path: (id) => `/jobs/${id}` },
  // example:end
  User: { label: 'User', permission: 'users.read' },
  AgentConnection: { label: 'Agent', permission: 'users.read', path: () => '/admin/agents' },
  WebhookSubscription: { label: 'Webhook', permission: 'webhooks.read' },
  ScheduleGroupState: { label: 'Schedule group', permission: 'schedule.read', path: () => '/schedule' },
  SettingRecord: { label: 'Setting', permission: 'settings.read', path: () => '/settings' },
}

/** What a person calls this type of record, also one that has no entry yet. */
export const recordLabel = (type: string) => recordTypes[type]?.label ?? sentence(type)
