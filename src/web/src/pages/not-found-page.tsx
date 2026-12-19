import { Link } from 'react-router'
import { usePageTitle } from '@/hooks/use-page-title'

export default function NotFoundPage() {
  usePageTitle('Page not found')
  return (
    <div className="flex flex-col gap-2">
      <h1 className="text-2xl font-semibold">Page not found</h1>
      <p className="text-muted-foreground">There is no page at this address.</p>
      <Link className="w-fit underline underline-offset-4" to="/">
        Go to the start page
      </Link>
    </div>
  )
}
