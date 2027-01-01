import type { ComponentProps } from 'react'
import { Field } from './Field'

interface TextFieldProps extends ComponentProps<'input'> {
  label: string
  error?: string
}

export function TextField({ label, error, ...input }: TextFieldProps) {
  return (
    <Field label={label} error={error}>
      {(control) => <input {...input} {...control} />}
    </Field>
  )
}
