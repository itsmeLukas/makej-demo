import { Outlet } from 'react-router'
import { useAuth } from '../features/auth/AuthContext'
import { ErrorState } from '../shared/ErrorState'
import { LoadingState } from '../shared/LoadingState'
import styles from './AppLayout.module.css'
import { Logo } from './Logo'
import { MainNavigation } from './MainNavigation'
import { UserMenu } from './UserMenu'

export function AppLayout() {
  const { session } = useAuth()

  return (
    <div className={styles.shell}>
      <header className={styles.header}>
        <div className={styles.headerContent}>
          <Logo />
          {session.status === 'authenticated' && <UserMenu userName={session.user.userName} />}
        </div>
      </header>
      <main className={styles.main}>
        <PageContent />
      </main>
      {session.status === 'authenticated' && <MainNavigation />}
    </div>
  )
}

/** Routes render only once it is known whether the user is signed in. */
function PageContent() {
  const { session, retry } = useAuth()

  if (session.status === 'loading') return <LoadingState />
  if (session.status === 'error') return <ErrorState error={session.error} onRetry={retry} />
  return <Outlet />
}
