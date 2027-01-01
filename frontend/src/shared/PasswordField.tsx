import { useState, type ComponentProps } from 'react'
import { Field } from './Field'
import styles from './PasswordField.module.css'

interface PasswordFieldProps extends Omit<ComponentProps<'input'>, 'type'> {
  label: string
  error?: string
}

/** A password input with a button that shows or hides what was typed. */
export function PasswordField({ label, error, ...input }: PasswordFieldProps) {
  const [visible, setVisible] = useState(false)

  return (
    <Field label={label} error={error}>
      {({ className, ...control }) => (
        <div className={styles.wrapper}>
          {/* A visible password is plain text, so the browser must not send it to a spell checker. */}
          <input
            {...input}
            {...control}
            className={`${className} ${styles.input}`}
            type={visible ? 'text' : 'password'}
            autoCapitalize="none"
            spellCheck={false}
          />
          <button
            type="button"
            className={styles.toggle}
            aria-label={visible ? 'Skrýt heslo' : 'Zobrazit heslo'}
            // Keeps the cursor in the input, so the mobile keyboard stays open.
            onMouseDown={(event) => event.preventDefault()}
            onClick={() => setVisible(!visible)}
          >
            <svg viewBox="0 0 24 24" className={styles.icon} aria-hidden="true">
              <path d="M2 12s3.5-7 10-7 10 7 10 7-3.5 7-10 7S2 12 2 12z" />
              <circle cx="12" cy="12" r="3" />
              {visible && <path d="M4 20 20 4" />}
            </svg>
          </button>
        </div>
      )}
    </Field>
  )
}
