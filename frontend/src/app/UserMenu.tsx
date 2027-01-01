import { useEffect, useId, useRef, useState, type FocusEvent } from 'react'
import { describeError } from '../api/errors'
import { useAuth } from '../features/auth/AuthContext'
import { Alert } from '../shared/Alert'
import { Button } from '../shared/Button'
import styles from './UserMenu.module.css'

export function UserMenu({ userName }: { userName: string }) {
  const { signOut } = useAuth()
  const [open, setOpen] = useState(false)
  const [pending, setPending] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const menuRef = useRef<HTMLDivElement>(null)
  const toggleRef = useRef<HTMLButtonElement>(null)
  const panelId = useId()

  useEffect(() => {
    if (!open) return

    function handlePointerDown(event: PointerEvent) {
      if (!menuRef.current?.contains(event.target as Node)) setOpen(false)
    }
    function handleKeyDown(event: KeyboardEvent) {
      if (event.key !== 'Escape') return
      setOpen(false)
      toggleRef.current?.focus()
    }

    document.addEventListener('pointerdown', handlePointerDown)
    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('pointerdown', handlePointerDown)
      document.removeEventListener('keydown', handleKeyDown)
    }
  }, [open])

  /** Closes the panel when keyboard focus moves on, so it does not cover the page. */
  function handleBlur({ currentTarget, relatedTarget }: FocusEvent) {
    if (relatedTarget && !currentTarget.contains(relatedTarget)) setOpen(false)
  }

  function handleToggle() {
    setError(null)
    setOpen(!open)
  }

  async function handleSignOut() {
    setPending(true)
    setError(null)
    try {
      await signOut()
    } catch (failure) {
      setError(`Odhlášení se nepovedlo. ${describeError(failure)}`)
      setPending(false)
      // The panel may have been closed meanwhile and the error must not go unnoticed.
      setOpen(true)
    }
  }

  return (
    <div ref={menuRef} className={styles.menu} onBlur={handleBlur}>
      <button
        ref={toggleRef}
        type="button"
        className={styles.avatar}
        aria-label={`Účet ${userName}`}
        aria-expanded={open}
        aria-controls={open ? panelId : undefined}
        onClick={handleToggle}
      >
        {userName.charAt(0).toUpperCase()}
      </button>
      {open && (
        <div id={panelId} className={styles.panel}>
          <p className={styles.userName}>{userName}</p>
          {error && <Alert>{error}</Alert>}
          <Button variant="quiet" disabled={pending} onClick={handleSignOut}>
            Odhlásit se
          </Button>
        </div>
      )}
    </div>
  )
}
