import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { describeError } from '../../api/errors'
import { Alert } from '../../shared/Alert'
import { Button } from '../../shared/Button'
import { ButtonLink } from '../../shared/ButtonLink'
import styles from '../../shared/Form.module.css'
import { TextAreaField } from '../../shared/TextAreaField'
import { TextField } from '../../shared/TextField'
import type { JobInput } from './jobsApi'

// Same limits as CreateJobRequest and UpdateJobRequest.
const NAME_MAX_LENGTH = 100
const DESCRIPTION_MAX_LENGTH = 1000

interface JobFormProps {
  initial?: JobInput
  submitLabel: string
  cancelTo: string
  onSubmit: (input: JobInput) => Promise<void>
}

export function JobForm({ initial, submitLabel, cancelTo, onSubmit }: JobFormProps) {
  const [error, setError] = useState<string | null>(null)
  const { register, handleSubmit, formState } = useForm({
    defaultValues: { name: initial?.name ?? '', description: initial?.description ?? '' },
  })

  const submit = handleSubmit(async ({ name, description }) => {
    setError(null)
    try {
      await onSubmit({ name: name.trim(), description: description.trim() || null })
    } catch (failure) {
      setError(describeError(failure))
    }
  })

  return (
    <form className={styles.form} onSubmit={submit} noValidate>
      {error && <Alert>{error}</Alert>}
      <TextField
        label="Název"
        error={formState.errors.name?.message}
        {...register('name', {
          validate: (value) => value.trim() !== '' || 'Zadej název zakázky.',
          maxLength: { value: NAME_MAX_LENGTH, message: `Nejvýš ${NAME_MAX_LENGTH} znaků.` },
        })}
      />
      <TextAreaField
        label="Popis (nepovinný)"
        rows={5}
        error={formState.errors.description?.message}
        {...register('description', {
          maxLength: {
            value: DESCRIPTION_MAX_LENGTH,
            message: `Nejvýš ${DESCRIPTION_MAX_LENGTH} znaků.`,
          },
        })}
      />
      <div className={styles.actions}>
        <Button type="submit" disabled={formState.isSubmitting}>
          {formState.isSubmitting ? 'Ukládám…' : submitLabel}
        </Button>
        <ButtonLink to={cancelTo} variant="quiet">
          Zrušit
        </ButtonLink>
      </div>
    </form>
  )
}
