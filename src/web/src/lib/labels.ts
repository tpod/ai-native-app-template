/** `archive_project` and `archiveProject` → `Archive project`. */
export function sentence(name: string) {
  const words = name.replace(/([a-z])([A-Z])/g, '$1 $2').replaceAll('_', ' ').toLowerCase()
  return words.charAt(0).toUpperCase() + words.slice(1)
}

/** Who called, in words. The http channel covers this web app and any other HTTP caller. */
export function channelLabel(channel: string) {
  if (channel === 'mcp') return 'AI agent'
  if (channel === 'in_process') return 'The system'
  return 'Web or API'
}
