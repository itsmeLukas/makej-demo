import { useCallback, useEffect, useState } from 'react'

type LoadState<T> =
  | { status: 'loading' }
  | { status: 'success'; data: T }
  | { status: 'error'; error: unknown }

type Load<T> = (signal: AbortSignal) => Promise<T>

/**
 * Loads data for a page. Pass a stable function (module level or useCallback); a new function
 * starts a new load and the previous request is cancelled, so an old response never wins.
 */
export function useLoad<T>(load: Load<T>) {
  const [result, setResult] = useState<{ load: Load<T>; state: LoadState<T> } | null>(null)
  const [version, setVersion] = useState(0)

  useEffect(() => {
    const controller = new AbortController()
    const finish = (state: LoadState<T>) => {
      if (!controller.signal.aborted) setResult({ load, state })
    }

    load(controller.signal).then(
      (data) => finish({ status: 'success', data }),
      (error: unknown) => finish({ status: 'error', error }),
    )

    return () => controller.abort()
  }, [load, version])

  /** Loads again. Data already on screen stays visible until the new response arrives. */
  const reload = useCallback(() => {
    setResult((current) => (current?.state.status === 'error' ? null : current))
    setVersion((current) => current + 1)
  }, [])

  // A result of a previous load function belongs to different data.
  const state: LoadState<T> = result?.load === load ? result.state : { status: 'loading' }
  return { state, reload }
}
