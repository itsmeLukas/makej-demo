import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Navigate, useLocation } from 'react-router'
import { describeError, isApiError } from '../../api/errors'
import { Alert } from '../../shared/Alert'
import { Button } from '../../shared/Button'
import formStyles from '../../shared/Form.module.css'
import { PasswordField } from '../../shared/PasswordField'
import { TextField } from '../../shared/TextField'
import { useAuth } from './AuthContext'
import type { Credentials } from './authApi'

const MAX_LENGTH = 256
const tooLong = { value: MAX_LENGTH, message: `Nejvýš ${MAX_LENGTH} znaků.` }

export function LoginPage() {
  const { session, signIn } = useAuth()
  const location = useLocation()
  const [error, setError] = useState<string | null>(null)
  const { register, handleSubmit, resetField, formState } = useForm<Credentials>({
    defaultValues: { userName: '', password: '' },
  })

  if (session.status === 'authenticated') {
    const from = (location.state as { from?: string } | null)?.from ?? '/jobs'
    return <Navigate to={from} replace />
  }

  const submit = handleSubmit(async (credentials) => {
    setError(null)
    try {
      await signIn(credentials)
    } catch (failure) {
      resetField('password')
      setError(describeLoginError(failure))
    }
  })

  const expired = session.status === 'anonymous' && session.expired

  return (
    <form className={formStyles.form} onSubmit={submit} noValidate>
      <h1>Přihlášení</h1>
      {expired && !error && <Alert tone="info">Přihlášení vypršelo. Přihlas se prosím znovu.</Alert>}
      {error && <Alert>{error}</Alert>}
      <TextField
        label="Uživatelské jméno"
        autoComplete="username"
        autoCapitalize="none"
        error={formState.errors.userName?.message}
        {...register('userName', { required: 'Zadej uživatelské jméno.', maxLength: tooLong })}
      />
      <PasswordField
        label="Heslo"
        autoComplete="current-password"
        error={formState.errors.password?.message}
        {...register('password', { required: 'Zadej heslo.', maxLength: tooLong })}
      />
      <Button type="submit" disabled={formState.isSubmitting}>
        {formState.isSubmitting ? 'Přihlašuji…' : 'Přihlásit se'}
      </Button>
    </form>
  )
}

/** The API answers a locked account and a wrong password the same way on purpose. */
function describeLoginError(error: unknown): string {
  return isApiError(error, 'unauthorized')
    ? 'Přihlášení se nepovedlo. Zkontroluj jméno a heslo. Po pěti chybných pokusech se účet na 5 minut zamkne.'
    : describeError(error)
}
