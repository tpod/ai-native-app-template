import { sentence } from '@/lib/labels'

/** `user.role_granted` → `Role granted`: what is around it already says which aggregate this is. */
export const eventLabel = (eventType: string) => sentence(eventType.slice(eventType.indexOf('.') + 1))
