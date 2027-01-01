import styles from './Chevron.module.css'

/** Marks a row that opens another page. */
export function Chevron() {
  return (
    <svg viewBox="0 0 10 16" className={styles.chevron} aria-hidden="true">
      <path d="m2 2 6 6-6 6" />
    </svg>
  )
}
