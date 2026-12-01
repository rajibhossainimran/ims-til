import { APP_ROUTES } from '@/app/config/constants'
import { LinkButton } from '@/components/ui/button'

function StatusPage({ title, text }: { title: string; text: string }) {
  return (
    <div className="flex min-h-[60vh] flex-col items-center justify-center gap-3 text-center">
      <h1 className="text-2xl font-bold text-ink">{title}</h1>
      <p className="max-w-sm text-muted">{text}</p>
      <LinkButton to={APP_ROUTES.DASHBOARD} variant="outline">Go to dashboard</LinkButton>
    </div>
  )
}

export const UnauthorizedPage = () => <StatusPage title="No access" text="Your role does not include this page. Ask an administrator if you need it." />
export const NotFoundPage = () => <StatusPage title="Page not found" text="The address may be wrong, or the page was moved." />
