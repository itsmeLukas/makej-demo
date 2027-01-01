import { useCallback, useEffect, useRef, useState } from 'react'

const LANGUAGE = 'cs-CZ'

const problems = {
  unavailable: 'Tenhle prohlížeč nemá český hlas. Návrh si přečti na obrazovce.',
  failed: 'Návrh se nepodařilo přečíst. Zkus Přečíst nahlas.',
}

/** Reads text aloud in the browser. Only a convenience: the same text is always on the screen. */
export function useSpeech() {
  const [problem, setProblem] = useState<string | null>(null)
  // Also keeps the utterance referenced; Chrome may otherwise drop its events.
  const current = useRef<SpeechSynthesisUtterance | null>(null)

  const stop = useCallback(() => {
    current.current = null
    getSynthesis()?.cancel()
  }, [])

  useEffect(() => {
    // Chrome starts loading the voices on the first call and returns none until they are ready.
    getSynthesis()?.getVoices()
    // Chrome keeps talking after a reload.
    window.addEventListener('pagehide', stop)
    return () => {
      window.removeEventListener('pagehide', stop)
      stop()
    }
  }, [stop])

  function speak(text: string) {
    stop()
    setProblem(null)

    const synthesis = getSynthesis()
    const voices = synthesis?.getVoices() ?? []
    const czechVoice = voices.find(({ lang }) => lang.toLowerCase().startsWith('cs'))
    if (!synthesis || (voices.length > 0 && !czechVoice)) {
      setProblem(problems.unavailable)
      return
    }

    const utterance = new SpeechSynthesisUtterance(text)
    utterance.lang = LANGUAGE
    utterance.voice = czechVoice ?? null
    // For example a browser that does not allow speech without a click. Stopping it on purpose
    // also ends with an error, but then the utterance is no longer the current one.
    utterance.onerror = () => {
      if (current.current === utterance) setProblem(problems.failed)
    }
    current.current = utterance
    synthesis.speak(utterance)
  }

  return { problem, speak, stop }
}

function getSynthesis(): SpeechSynthesis | null {
  return 'speechSynthesis' in window ? window.speechSynthesis : null
}
