import { BrowserRouter } from 'react-router-dom'
import { MutationCache, QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { Toaster, toast } from 'sonner'
import { AppRoutes } from '@/app/router/AppRoutes'
import { TopProgress } from '@/components/ui/loader'
import type { ApiError } from '@/shared/api/client'

const queryClient = new QueryClient({
  mutationCache: new MutationCache({ onError: (error) => { toast.error((error as unknown as ApiError).message) } }),
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      // Retrying a refused or missing record only delays the message.
      retry: (count, error) => count < 1 && !((error as unknown as ApiError).status! < 500),
    },
  },
})

export function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <TopProgress />
        <AppRoutes />
        {/* Top middle: over the empty middle of the header bar, away from the page and panel buttons. */}
        <Toaster position="top-center" offset={{ top: 10 }} mobileOffset={{ top: 10 }} richColors />
      </BrowserRouter>
    </QueryClientProvider>
  )
}
