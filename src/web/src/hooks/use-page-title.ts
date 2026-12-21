import { use, useEffect } from 'react'
import { PageTitleContext } from '@/lib/page-title-context'

/**
 * Names the browser tab after the page, and the last breadcrumb of a record. Every page calls it; leave `title` out
 * while the name is still loading.
 */
export function usePageTitle(title?: string) {
  const setPageTitle = use(PageTitleContext)
  useEffect(() => {
    document.title = title ? `${title} · AppTemplate` : 'AppTemplate'
    setPageTitle(title)
    return () => setPageTitle(undefined)
  }, [title, setPageTitle])
}
