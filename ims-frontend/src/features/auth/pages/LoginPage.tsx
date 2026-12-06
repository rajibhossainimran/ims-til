import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { useSearchParams } from 'react-router-dom'
import { useQueryClient } from '@tanstack/react-query'
import { AlertCircle, ArrowRight, Eye, EyeOff, Lock, User } from 'lucide-react'
import office from '@/assets/images/office.jpg'
import { env } from '@/app/config/env'
import { Button, IconButton } from '@/components/ui/button'
import { Field, Input } from '@/components/ui/form'
import type { ApiError } from '@/shared/api/client'
import { SystemTitle } from '../components/SystemTitle'
import { useAuthStore } from '../store/auth.store'

const control = 'h-12 rounded-xl bg-canvas pl-11 text-[15px] focus:bg-white'
const leading = 'pointer-events-none absolute top-1/2 left-3.5 size-[18px] -translate-y-1/2 text-muted'

export function LoginPage() {
  const [params] = useSearchParams()
  const client = useQueryClient()
  const login = useAuthStore((s) => s.login)
  const [error, setError] = useState<string | null>(params.get('expired') ? 'Your session has ended. Please sign in again.' : null)
  const [visible, setVisible] = useState(false)
  const [capsLock, setCapsLock] = useState(false)
  const { register, handleSubmit, formState: { errors, isSubmitting } } = useForm<{ identifier: string; password: string }>()

  const submit = handleSubmit(async ({ identifier, password }) => {
    setError(null)
    client.clear()
    try {
      await login(identifier, password) // GuestGuard then opens the app
    } catch (e) {
      setError((e as ApiError).message)
    }
  })

  return (
    <div className="relative isolate flex min-h-dvh flex-col bg-ink bg-cover bg-center bg-no-repeat lg:bg-[length:auto_100%] lg:bg-left lg:h-dvh lg:min-h-[620px] lg:flex-row" style={{ backgroundImage: `url(${office})` }}>
      {/* The office photo, lightly darkened so the white title stays readable. */}
      <div aria-hidden className="absolute inset-0 -z-10 bg-gradient-to-r from-ink/45 via-ink/15 to-transparent max-lg:bg-gradient-to-b" />
      <div className="flex min-w-0 flex-col px-6 pt-7 text-white drop-shadow-[0_2px_6px_rgba(0,0,0,0.55)] lg:flex-1 lg:p-10 lg:pr-4 xl:p-14 xl:pr-6">
        <SystemTitle className="w-full max-w-[300px] sm:max-w-sm lg:max-w-[min(520px,92%)]" />
      </div>

      <div className="mt-4 flex flex-1 lg:mt-0 lg:w-[48%] lg:max-w-[660px] lg:flex-none lg:p-4">
        <div className="flex w-full flex-col rounded-t-[28px] bg-white px-6 py-8 sm:px-10 lg:overflow-y-auto lg:rounded-[28px] lg:py-10">
          <form onSubmit={submit} className="mx-auto my-auto w-full max-w-md space-y-5" noValidate>
            <div className="pb-1">
              <h2 className="text-[28px] leading-tight font-bold tracking-tight text-ink">Sign in</h2>
              <p className="mt-1.5 text-[15px] text-muted">Enter your username and password to continue.</p>
            </div>
            {error && (
              <p role="alert" className="pop flex gap-2.5 rounded-xl bg-damaged-soft px-4 py-3 font-medium text-damaged">
                <AlertCircle className="mt-px size-[18px] shrink-0" /><span className="min-w-0 break-words">{error}</span>
              </p>
            )}
            <Field label="Username or email" error={errors.identifier?.message}>
              <span className="relative block">
                <Input autoComplete="username" autoCapitalize="none" spellCheck={false} autoFocus aria-invalid={!!errors.identifier} className={control}
                  {...register('identifier', { required: 'Enter your username or email' })} />
                <User className={leading} />
              </span>
            </Field>
            <Field label="Password" error={errors.password?.message} hint={capsLock ? 'Caps Lock is on' : undefined}>
              <span className="relative block">
                <Input type={visible ? 'text' : 'password'} autoComplete="current-password" maxLength={72} aria-invalid={!!errors.password} className={`${control} pr-12`}
                  onKeyUp={(e) => setCapsLock(e.getModifierState?.('CapsLock') ?? false)} {...register('password', { required: 'Enter your password' })} />
                <Lock className={leading} />
                <IconButton label={visible ? 'Hide password' : 'Show password'} className="absolute top-1.5 right-1.5 size-9" onClick={() => setVisible(!visible)}>
                  {visible ? <EyeOff className="size-[18px]" /> : <Eye className="size-[18px]" />}
                </IconButton>
              </span>
            </Field>
            <Button type="submit" className="group h-12 w-full rounded-xl text-[15px]" loading={isSubmitting}>
              Sign in{!isSubmitting && <ArrowRight className="size-[18px] transition-transform group-hover:translate-x-1 motion-reduce:transition-none" />}
            </Button>
            <p className="text-[13px] text-muted">Forgot your password? Your administrator can reset it.</p>
          </form>
          <p className="mx-auto mt-8 w-full max-w-md text-[13px] text-muted">© {new Date().getFullYear()} {env.COMPANY}</p>
        </div>
      </div>
    </div>
  )
}
