import type { ComponentProps } from 'react'
import { Field } from './Field'

interface SelectFieldProps extends ComponentProps<'select'> {
  label: string
  error?: string
}

export function SelectField({ label, error, ...select }: SelectFieldProps) {
  return (
    <Field label={label} error={error}>
      {(control) => <select {...select} {...control} />}
    </Field>
  )
}
