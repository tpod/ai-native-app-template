import { FileQuestionIcon } from 'lucide-react'
import { Link } from 'react-router'
import { EmptyState } from '@/components/empty-state'
import { Button } from '@/components/ui/button'
import { usePageTitle } from '@/hooks/use-page-title'

export default function NotFoundPage() {
  usePageTitle('Page not found')
  return (
    <EmptyState
      icon={FileQuestionIcon}
      title="Page not found"
      description="There is no page at this address."
      level={1}
      action={
        <Button asChild variant="outline" size="sm">
          <Link to="/">Go to the start page</Link>
        </Button>
      }
    />
  )
}
