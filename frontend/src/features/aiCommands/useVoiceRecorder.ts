import { useCallback, useEffect, useRef, useState } from 'react'

const MIN_DURATION_MS = 500
const MAX_DURATION_MS = 60_000
// Same limits as TranscribeCommandEndpoint, which accepts WebM and MP4.
const MIN_AUDIO_BYTES = 1024
const MAX_AUDIO_BYTES = 2 * 1024 * 1024
const MIME_TYPES = ['audio/webm;codecs=opus', 'audio/webm', 'audio/mp4']

const problems = {
  unsupported: 'Tenhle prohlížeč neumí nahrávat zvuk. Povel napiš do textového pole.',
  denied: 'Přístup k mikrofonu je zakázaný. Povol ho v nastavení prohlížeče, nebo povel napiš.',
  noMicrophone: 'Nenašel se žádný mikrofon. Připoj ho, nebo povel napiš.',
  failed: 'Nahrávání se nepovedlo. Zkus to znovu, nebo povel napiš.',
  releasedEarly: 'Mikrofon je připravený. Drž tlačítko po celou dobu, co mluvíš.',
  tooShort: 'Nahrávka je příliš krátká. Drž tlačítko po celou dobu, co mluvíš.',
  tooLarge: 'Nahrávka je příliš velká. Zkus kratší povel, nebo ho napiš.',
}

export type RecorderStatus = 'idle' | 'requesting' | 'recording'

/** One press of the microphone button, from asking for permission to the finished recording. */
interface Session {
  stream?: MediaStream
  recorder?: MediaRecorder
  timer?: ReturnType<typeof setTimeout>
}

interface VoiceRecorderOptions {
  onRecorded: (audio: Blob) => void
  onProblem: (message: string) => void
}

/**
 * Push-to-talk recording. A callback that finds its session is no longer the current one belongs
 * to a cancelled recording and must not do anything.
 */
export function useVoiceRecorder({ onRecorded, onProblem }: VoiceRecorderOptions) {
  const [status, setStatus] = useState<RecorderStatus>('idle')
  const currentSession = useRef<Session | null>(null)

  /** Ends the current session and releases the microphone and the timer. */
  const closeSession = useCallback(() => {
    const session = currentSession.current
    currentSession.current = null
    setStatus('idle')
    clearTimeout(session?.timer)
    if (session?.stream) stopTracks(session.stream)
  }, [])

  /** Throws the recording away. */
  const cancel = useCallback(() => {
    const recorder = currentSession.current?.recorder
    closeSession()
    stopRecorder(recorder)
  }, [closeSession])

  useEffect(() => {
    // Another window or a permission dialog may swallow the release of the button.
    window.addEventListener('blur', cancel)
    return () => {
      window.removeEventListener('blur', cancel)
      cancel()
    }
  }, [cancel])

  async function start() {
    if (currentSession.current) return

    const mimeType = findMimeType()
    if (!mimeType) {
      onProblem(problems.unsupported)
      return
    }

    const session: Session = {}
    currentSession.current = session
    setStatus('requesting')

    try {
      const stream = await navigator.mediaDevices.getUserMedia({ audio: true })

      // The button was released while the browser was asking for permission.
      if (currentSession.current !== session) {
        stopTracks(stream)
        if (!currentSession.current) onProblem(problems.releasedEarly)
        return
      }

      session.stream = stream
      session.recorder = startRecorder(session, stream, mimeType)
      session.timer = setTimeout(stop, MAX_DURATION_MS)
      setStatus('recording')
    } catch (error) {
      if (currentSession.current === session) cancel()
      onProblem(describeMicrophoneError(error))
    }
  }

  function startRecorder(session: Session, stream: MediaStream, mimeType: string) {
    const recorder = new MediaRecorder(stream, { mimeType })
    const chunks: Blob[] = []
    const startedAt = performance.now()

    recorder.ondataavailable = (event) => chunks.push(event.data)
    recorder.onerror = () => {
      if (currentSession.current !== session) return
      cancel()
      onProblem(problems.failed)
    }
    recorder.onstop = () => {
      if (currentSession.current !== session) return
      closeSession()

      const audio = new Blob(chunks, { type: mimeType })
      const isTooShort = performance.now() - startedAt < MIN_DURATION_MS
      if (isTooShort || audio.size < MIN_AUDIO_BYTES) onProblem(problems.tooShort)
      else if (audio.size > MAX_AUDIO_BYTES) onProblem(problems.tooLarge)
      else onRecorded(audio)
    }

    recorder.start()
    return recorder
  }

  /** Finishes the recording. The data arrive in onstop, which also releases the microphone. */
  function stop() {
    const recorder = currentSession.current?.recorder
    if (recorder) stopRecorder(recorder)
    else cancel()
  }

  return { status, start, stop, cancel }
}

function findMimeType(): string | undefined {
  // Browsers offer the microphone only on HTTPS and localhost.
  if (!navigator.mediaDevices || typeof MediaRecorder === 'undefined') return undefined
  return MIME_TYPES.find((type) => MediaRecorder.isTypeSupported(type))
}

function stopTracks(stream: MediaStream) {
  stream.getTracks().forEach((track) => track.stop())
}

function stopRecorder(recorder: MediaRecorder | undefined) {
  if (recorder && recorder.state !== 'inactive') recorder.stop()
}

function describeMicrophoneError(error: unknown): string {
  const name = error instanceof DOMException ? error.name : ''
  if (name === 'NotAllowedError') return problems.denied
  if (name === 'NotFoundError') return problems.noMicrophone
  return problems.failed
}
