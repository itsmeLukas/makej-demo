import type { ComponentProps } from 'react'
import { Field } from './Field'

interface TextAreaFieldProps extends ComponentProps<'textarea'> {
  label: string
  error?: string
}

export function TextAreaField({ label, error, ...textarea }: TextAreaFieldProps) {
  return (
    <Field label={label} error={error}>
      {(control) => <textarea {...textarea} {...control} />}
    </Field>
  )
}
