import { Link } from 'react-router'
import { PageHeader } from '@/components/page-header'
import { usePageTitle } from '@/hooks/use-page-title'

export default function NotFoundPage() {
  usePageTitle('Page not found')
  return (
    <div className="flex flex-col gap-4">
      <PageHeader title="Page not found" description="There is no page at this address." />
      <Link className="w-fit underline underline-offset-4" to="/">
        Go to the start page
      </Link>
    </div>
  )
}
