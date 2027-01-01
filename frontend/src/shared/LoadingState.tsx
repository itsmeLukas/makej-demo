import styles from './LoadingState.module.css'

export function LoadingState() {
  return (
    <output className={styles.loading}>
      <span className={styles.spinner} aria-hidden="true" />
      Načítám…
    </output>
  )
}
