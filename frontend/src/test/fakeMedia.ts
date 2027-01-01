/** Replaces the browser audio APIs that jsdom does not have. Call `vi.unstubAllGlobals` after. */
export function installFakeMedia() {
  const state = {
    /** Size of the next recording. */
    audioBytes: 4096,
    /** Resolves the microphone permission. Replace it to delay or reject the request. */
    requestMicrophone: (): Promise<void> => Promise.resolve(),
    tracks: [] as { stop: ReturnType<typeof vi.fn> }[],
    recorders: [] as FakeMediaRecorder[],
    /** Sentences read aloud, in order. */
    spoken: [] as FakeUtterance[],
    voices: [{ lang: 'en-US' }, { lang: 'cs-CZ' }],
    isMicrophoneReleased: () => state.tracks.every((track) => track.stop.mock.calls.length > 0),
  }

  class FakeMediaRecorder {
    static isTypeSupported = (type: string) => type === 'audio/mp4'
    state = 'inactive'
    ondataavailable?: (event: { data: Blob }) => void
    onstop?: () => void

    constructor() {
      state.recorders.push(this)
    }
    start() {
      this.state = 'recording'
    }
    /** Like the browser, delivers the data asynchronously and even when nobody wants them. */
    stop() {
      this.state = 'inactive'
      setTimeout(() => {
        this.ondataavailable?.({ data: new Blob(['x'.repeat(state.audioBytes)]) })
        this.onstop?.()
      })
    }
  }

  class FakeUtterance {
    lang = ''
    voice: unknown = null
    onerror?: () => void
    text: string

    constructor(text: string) {
      this.text = text
    }
  }

  const speechSynthesis = {
    getVoices: () => state.voices,
    speak: (utterance: FakeUtterance) => state.spoken.push(utterance),
    cancel: vi.fn(),
  }

  vi.stubGlobal('MediaRecorder', FakeMediaRecorder)
  vi.stubGlobal('SpeechSynthesisUtterance', FakeUtterance)
  vi.stubGlobal('speechSynthesis', speechSynthesis)
  Object.defineProperty(navigator, 'mediaDevices', {
    configurable: true,
    value: {
      getUserMedia: async () => {
        await state.requestMicrophone()
        const track = { stop: vi.fn() }
        state.tracks.push(track)
        return { getTracks: () => [track] }
      },
    },
  })
  // jsdom does not implement pointer capture.
  HTMLElement.prototype.setPointerCapture = () => {}

  return { state, stopSpeaking: speechSynthesis.cancel }
}
