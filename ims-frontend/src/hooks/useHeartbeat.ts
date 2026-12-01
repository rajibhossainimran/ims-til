import { useEffect } from 'react'
import { api } from '@/shared/api/client'

/** Tells the server once a minute that this user has the system open, for the online status. */
export function useHeartbeat() {
  useEffect(() => {
    const beat = () => { api.post('/auth/heartbeat').catch(() => undefined) } // presence must never disturb the work
    const onVisible = () => { if (document.visibilityState === 'visible') beat() }
    beat()
    const timer = setInterval(beat, 60_000)
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      clearInterval(timer)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [])
}
