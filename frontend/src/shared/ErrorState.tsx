import { describeError } from '../api/errors'
import { Alert } from './Alert'
import { Button } from './Button'
import formStyles from './Form.module.css'

interface ErrorStateProps {
  error: unknown
  onRetry: () => void
}

export function ErrorState({ error, onRetry }: ErrorStateProps) {
  return (
    <div className={formStyles.form}>
      <Alert>{describeError(error)}</Alert>
      <Button variant="quiet" onClick={onRetry}>
        Zkusit znovu
      </Button>
    </div>
  )
}
