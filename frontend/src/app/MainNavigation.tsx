import { Link, useLocation } from 'react-router'
import styles from './MainNavigation.module.css'

const NEW_JOB_PATH = '/jobs/new'
const AI_PATH = '/ai'

export function MainNavigation() {
  const { pathname } = useLocation()
  const isNewJob = pathname === NEW_JOB_PATH

  return (
    <nav className={styles.navigation} aria-label="Hlavní navigace">
      <div className={styles.items}>
        <Link
          to="/jobs"
          className={styles.item}
          aria-current={pathname.startsWith('/jobs') && !isNewJob ? 'page' : undefined}
        >
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <path d="M3 6a2 2 0 0 1 2-2h4l2 3h8a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" />
          </svg>
          Zakázky
        </Link>
        <Link to={NEW_JOB_PATH} className={styles.item} aria-current={isNewJob ? 'page' : undefined}>
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <circle cx="12" cy="12" r="9" />
            <path d="M12 8v8m-4-4h8" />
          </svg>
          Nová zakázka
        </Link>
        <Link
          to={AI_PATH}
          className={styles.item}
          aria-current={pathname === AI_PATH ? 'page' : undefined}
        >
          <svg viewBox="0 0 24 24" aria-hidden="true">
            <rect x="9" y="3" width="6" height="11" rx="3" />
            <path d="M5 11a7 7 0 0 0 14 0m-7 7v3m-3 0h6" />
          </svg>
          AI asistent
        </Link>
      </div>
    </nav>
  )
}
