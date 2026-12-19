import { useEffect } from 'react'

/** Names the browser tab after the page. Every page calls it; leave `title` out while the name is still loading. */
export function usePageTitle(title?: string) {
  useEffect(() => {
    document.title = title ? `${title} · AppTemplate` : 'AppTemplate'
  }, [title])
}
