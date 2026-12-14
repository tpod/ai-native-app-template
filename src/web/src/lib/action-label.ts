/** `archive_project` → `Archive project`. */
export function actionLabel(action: string) {
  const words = action.replaceAll('_', ' ')
  return words.charAt(0).toUpperCase() + words.slice(1)
}
