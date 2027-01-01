import { Link } from 'react-router'
import styles from './Logo.module.css'

export function Logo() {
  return (
    <Link to="/" className={styles.logo}>
      <svg viewBox="0 0 32 20" className={styles.mark} aria-hidden="true">
        <path d="M2 18 4 11l6-2 3-6 9-2 8 9-2 8z" fill="currentColor" />
        <path d="m22 1-4 8 4 9m-4-9H10" className={styles.crack} />
      </svg>
      MAKEJ
    </Link>
  )
}
