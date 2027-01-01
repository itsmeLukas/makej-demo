import { Link } from 'react-router'
import { isApiError } from '../../api/errors'
import { ErrorState } from '../../shared/ErrorState'

interface JobLoadErrorProps {
  error: unknown
  onRetry: () => void
}

export function JobLoadError({ error, onRetry }: JobLoadErrorProps) {
  if (!isApiError(error, 'notFound')) return <ErrorState error={error} onRetry={onRetry} />

  return (
    <>
      <h1>Zakázka nenalezena</h1>
      <p>
        Zakázka s touto adresou neexistuje. <Link to="/jobs">Zpět na zakázky</Link>
      </p>
    </>
  )
}
