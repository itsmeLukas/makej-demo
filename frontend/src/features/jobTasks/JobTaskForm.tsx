import { useState, type BaseSyntheticEvent } from 'react'
import { useForm } from 'react-hook-form'
import { describeError } from '../../api/errors'
import { Alert } from '../../shared/Alert'
import { Button } from '../../shared/Button'
import { ButtonLink } from '../../shared/ButtonLink'
import styles from '../../shared/Form.module.css'
import { SelectField } from '../../shared/SelectField'
import { TextField } from '../../shared/TextField'
import { formatCrewMember, type CrewMember } from '../crew/crewApi'
import type { JobTaskInput } from './jobTasksApi'

// Same limit as CreateJobTaskRequest and UpdateJobTaskRequest.
const NAME_MAX_LENGTH = 200

interface JobTaskFormProps {
  initial?: JobTaskInput
  crewMembers: CrewMember[]
  submitLabel: string
  cancelTo: string
  onSubmit: (input: JobTaskInput) => Promise<void>
}

export function JobTaskForm({
  initial,
  crewMembers,
  submitLabel,
  cancelTo,
  onSubmit,
}: JobTaskFormProps) {
  const [error, setError] = useState<string | null>(null)
  const { register, handleSubmit, setError: setFieldError, formState } = useForm({
    defaultValues: {
      name: initial?.name ?? '',
      dueDate: initial?.dueDate ?? '',
      assigneeId: initial?.assigneeId ?? '',
    },
  })

  const submit = handleSubmit(async ({ name, dueDate, assigneeId }, event) => {
    setError(null)
    if (hasIncompleteDueDate(event)) {
      setFieldError('dueDate', { message: 'Doplň celé platné datum.' }, { shouldFocus: true })
      return
    }
    try {
      // An empty date or select is "", which the API cannot read as a date or an ID.
      await onSubmit({
        name: name.trim(),
        dueDate: dueDate || null,
        assigneeId: assigneeId || null,
      })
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
          validate: (value) => value.trim() !== '' || 'Zadej název úkolu.',
          maxLength: { value: NAME_MAX_LENGTH, message: `Nejvýš ${NAME_MAX_LENGTH} znaků.` },
        })}
      />
      <TextField
        label="Termín (nepovinný)"
        type="date"
        max="9999-12-31"
        error={formState.errors.dueDate?.message}
        {...register('dueDate')}
      />
      <SelectField label="Pracovník (nepovinný)" {...register('assigneeId')}>
        <option value="">Nepřiřazeno</option>
        {crewMembers.map((member) => (
          <option key={member.id} value={member.id}>
            {formatCrewMember(member)}
          </option>
        ))}
      </SelectField>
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

/**
 * A half-filled date has the value "" just like an empty one. Without this check, saving would
 * silently remove the date.
 */
function hasIncompleteDueDate(event: BaseSyntheticEvent | undefined): boolean {
  const form: unknown = event?.target
  const input = form instanceof HTMLFormElement ? form.elements.namedItem('dueDate') : null
  return input instanceof HTMLInputElement && input.validity.badInput
}
