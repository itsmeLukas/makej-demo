import type { KeyboardEvent, PointerEvent } from 'react'
import styles from './MicrophoneButton.module.css'

interface MicrophoneButtonProps {
  recording: boolean
  disabled: boolean
  onStart: () => void
  onStop: () => void
  onCancel: () => void
}

/**
 * Records while it is held by mouse, touch, Space or Enter. Releasing the pointer outside
 * the button, Escape and losing focus throw the recording away.
 */
export function MicrophoneButton({
  recording,
  disabled,
  onStart,
  onStop,
  onCancel,
}: MicrophoneButtonProps) {
  function handlePointerDown(event: PointerEvent<HTMLButtonElement>) {
    if (event.button !== 0 || !event.isPrimary) return
    // The release then comes to the button even when the pointer has left it.
    event.currentTarget.setPointerCapture(event.pointerId)
    onStart()
  }

  function handlePointerUp(event: PointerEvent<HTMLButtonElement>) {
    if (isInside(event)) onStop()
    else onCancel()
  }

  function handleKeyDown(event: KeyboardEvent) {
    if (event.key === 'Escape') onCancel()
    if (!isTalkKey(event)) return
    event.preventDefault()
    if (!event.repeat) onStart()
  }

  function handleKeyUp(event: KeyboardEvent) {
    if (isTalkKey(event)) onStop()
  }

  return (
    <button
      type="button"
      className={`${styles.button} ${recording ? styles.recording : ''}`}
      aria-label="Podrž a mluv"
      disabled={disabled}
      onPointerDown={handlePointerDown}
      onPointerUp={handlePointerUp}
      onPointerCancel={onCancel}
      onKeyDown={handleKeyDown}
      onKeyUp={handleKeyUp}
      onBlur={onCancel}
      // A long press on a touch screen would open the menu instead of recording.
      onContextMenu={(event) => event.preventDefault()}
    >
      <svg viewBox="0 0 24 24" aria-hidden="true">
        <rect x="9" y="3" width="6" height="11" rx="3" />
        <path d="M5 11a7 7 0 0 0 14 0m-7 7v3m-3 0h6" />
      </svg>
    </button>
  )
}

function isTalkKey({ key }: KeyboardEvent): boolean {
  return key === ' ' || key === 'Enter'
}

function isInside({ currentTarget, clientX, clientY }: PointerEvent<HTMLButtonElement>): boolean {
  const { left, right, top, bottom } = currentTarget.getBoundingClientRect()
  return clientX >= left && clientX <= right && clientY >= top && clientY <= bottom
}
