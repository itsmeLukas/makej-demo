import { act, fireEvent, screen, waitFor, within } from '@testing-library/react'
import type { UserEvent } from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { buildJob, testUser, useFakeBackend } from '../../test/fakeBackend'
import { installFakeMedia } from '../../test/fakeMedia'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'

const command = 'Vytvoř zakázku Rekonstrukce koupelny u Nováků.'
const jobName = 'Rekonstrukce koupelny u Nováků'

/** Signed-in backend with the AI endpoints. Every call is recorded in `calls`. */
function useAiBackend(options: { expiresInMs?: number } = {}) {
  return serveAi(useFakeBackend({ signedIn: true }), options)
}

function serveAi(
  backend: ReturnType<typeof useFakeBackend>,
  { expiresInMs = 600_000 }: { expiresInMs?: number },
) {
  const calls: string[] = []
  const proposals: string[] = []

  /** Records the call and checks the session and CSRF token like the real API. */
  function accept(request: Request, call: string) {
    calls.push(call)
    return backend.rejectWrite(request)
  }

  server.use(
    http.post('/api/ai/commands/transcribe', ({ request }) => {
      const rejection = accept(request, 'transcribe')
      return rejection ?? HttpResponse.json({ text: command })
    }),
    http.post('/api/ai/commands/interpret', async ({ request }) => {
      const { text } = (await request.clone().json()) as { text: string }
      const rejection = accept(request, `interpret ${text}`)
      if (rejection) return rejection
      proposals.push(`proposal-${proposals.length + 1}`)
      return HttpResponse.json({
        outcome: 'CreateJob',
        proposalId: proposals.at(-1),
        name: jobName,
        description: 'Výměna obkladů',
        expiresAt: new Date(Date.now() + expiresInMs).toISOString(),
      })
    }),
    http.post('/api/ai/proposals/:id/confirm', ({ request, params }) => {
      const rejection = accept(request, `confirm ${String(params.id)}`)
      if (rejection) return rejection
      const job = buildJob({ name: jobName })
      backend.state.jobs = [job]
      return HttpResponse.json({ createdEntityId: job.id, actionType: 'CreateJob' })
    }),
    http.post('/api/ai/proposals/:id/cancel', ({ request, params }) => {
      const rejection = accept(request, `cancel ${String(params.id)}`)
      return rejection ?? new HttpResponse(null, { status: 204 })
    }),
  )

  return { calls }
}

const microphone = () => screen.findByRole('button', { name: 'Podrž a mluv' })
const textField = () => screen.findByLabelText('Povel')
const button = (name: string) => screen.getByRole('button', { name })
const isIdle = () => screen.findByText(/^Podrž mikrofon/)

async function send(user: UserEvent, text = command) {
  const field = await textField()
  await user.clear(field)
  await user.type(field, text)
  await user.click(button('Odeslat'))
}

async function hold() {
  fireEvent.pointerDown(await microphone(), { button: 0, isPrimary: true })
  await screen.findByText(/^Nahrávám/)
}

/** Moves the clock the recorder measures by, so that tests do not wait for real speech. */
function speakFor(ms: number) {
  const now = performance.now()
  vi.spyOn(performance, 'now').mockImplementation(() => now + ms)
}

async function release() {
  fireEvent.pointerUp(await microphone())
}

async function record() {
  await hold()
  speakFor(2000)
  await release()
}

let media: ReturnType<typeof installFakeMedia>

beforeEach(() => {
  media = installFakeMedia()
})
afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
})

describe('AI proposal', () => {
  it('is created from text and becomes a job only after the user confirms it', async () => {
    const { calls } = useAiBackend()
    const user = renderApp('/jobs')
    await user.click(await screen.findByRole('link', { name: 'AI asistent' }))

    await send(user)
    const proposal = within(await screen.findByRole('region', { name: 'Návrh' }))
    expect(proposal.getByText('Vytvořit zakázku')).toBeInTheDocument()
    expect(proposal.getByText(jobName)).toBeInTheDocument()
    expect(proposal.getByText('Výměna obkladů')).toBeInTheDocument()
    expect(calls).toEqual([`interpret ${command}`])

    await user.dblClick(button('Potvrdit'))
    await user.click(await screen.findByRole('link', { name: 'Otevřít zakázku' }))

    expect(await screen.findByRole('heading', { name: jobName, level: 1 })).toBeInTheDocument()
    expect(calls).toEqual([`interpret ${command}`, 'confirm proposal-1'])
  })

  it('is sent once on a double click and never for an empty or too long text', async () => {
    const { calls } = useAiBackend()
    const user = renderApp('/ai')

    await send(user, '   ')
    expect(await screen.findByText('Napiš nebo nadiktuj povel.')).toBeInTheDocument()
    fireEvent.change(await textField(), { target: { value: 'x'.repeat(2001) } })
    await user.click(button('Odeslat'))
    expect(await screen.findByText('Nejvýš 2000 znaků.')).toBeInTheDocument()
    expect(calls).toEqual([])

    fireEvent.change(await textField(), { target: { value: command } })
    await user.dblClick(button('Odeslat'))
    await screen.findByRole('region', { name: 'Návrh' })
    expect(calls).toEqual([`interpret ${command}`])
  })

  it('can be cancelled and the text stays for a correction', async () => {
    const { calls } = useAiBackend()
    const user = renderApp('/ai')
    await send(user)

    await user.click(await screen.findByRole('button', { name: 'Zrušit' }))

    await waitFor(() => expect(screen.queryByRole('region')).not.toBeInTheDocument())
    expect(await textField()).toHaveValue(command)
    expect(calls.at(-1)).toBe('cancel proposal-1')
  })

  it('is cancelled before a corrected command creates a new one', async () => {
    const { calls } = useAiBackend()
    const user = renderApp('/ai')
    await send(user, 'První')
    await screen.findByRole('region', { name: 'Návrh' })

    await send(user, 'Druhý')
    await waitFor(() => expect(calls).toHaveLength(3))
    await user.click(await screen.findByRole('button', { name: 'Potvrdit' }))

    await screen.findByRole('link', { name: 'Otevřít zakázku' })
    expect(calls).toEqual([
      'interpret První',
      'cancel proposal-1',
      'interpret Druhý',
      'confirm proposal-2',
    ])
  })

  it('blocks a new command when the old proposal could not be cancelled', async () => {
    const { calls } = useAiBackend()
    const user = renderApp('/ai')
    await send(user)
    await screen.findByRole('region', { name: 'Návrh' })
    server.use(http.post('/api/ai/proposals/:id/cancel', () => HttpResponse.error()))

    await user.click(button('Odeslat'))

    expect(await screen.findByRole('alert')).toHaveTextContent('Návrh se nepodařilo zrušit')
    expect(calls).toEqual([`interpret ${command}`])
    expect(button('Potvrdit')).toBeEnabled()
  })

  it('cannot be confirmed after it expires', async () => {
    useAiBackend({ expiresInMs: 50 })
    const user = renderApp('/ai')
    await send(user)

    expect(await screen.findByText('Platnost vypršela')).toBeInTheDocument()
    expect(button('Potvrdit')).toBeDisabled()
  })

  it('disappears when the server refuses to confirm it', async () => {
    useAiBackend()
    server.use(
      http.post('/api/ai/proposals/:id/confirm', () => new HttpResponse(null, { status: 409 })),
    )
    const user = renderApp('/ai')
    await send(user)

    await user.click(await screen.findByRole('button', { name: 'Potvrdit' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Návrh už nejde potvrdit')
    expect(screen.queryByRole('button', { name: 'Potvrdit' })).not.toBeInTheDocument()
  })

  it('claims nothing after a lost connection and lets the user confirm again', async () => {
    const { calls } = useAiBackend()
    server.use(
      http.post('/api/ai/proposals/:id/confirm', () => HttpResponse.error(), { once: true }),
    )
    const user = renderApp('/ai')
    await send(user)

    await user.click(await screen.findByRole('button', { name: 'Potvrdit' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Nevíme, jestli zakázka vznikla')
    expect(calls).toEqual([`interpret ${command}`])

    await user.click(button('Potvrdit'))
    expect(await screen.findByRole('link', { name: 'Otevřít zakázku' })).toBeInTheDocument()
  })
})

describe('command without a proposal', () => {
  it.each([
    ['NeedsClarification', 'Doplň název'],
    ['Unsupported', 'zatím jen zakládá zakázky'],
    ['MultipleActions', 'víc akcí najednou'],
  ])('explains %s and keeps the text', async (outcome, explanation) => {
    useAiBackend()
    server.use(http.post('/api/ai/commands/interpret', () => HttpResponse.json({ outcome })))
    const user = renderApp('/ai')

    await send(user)

    expect(await screen.findByText(new RegExp(explanation))).toBeInTheDocument()
    expect(await textField()).toHaveValue(command)
    expect(screen.queryByRole('button', { name: 'Potvrdit' })).not.toBeInTheDocument()
    expect(media.state.spoken).toEqual([])
  })

  it('keeps the text after an AI failure, and sending then works', async () => {
    useAiBackend()
    server.use(
      http.post('/api/ai/commands/interpret', () => new HttpResponse(null, { status: 504 }), {
        once: true,
      }),
    )
    const user = renderApp('/ai')
    await send(user)

    expect(await screen.findByRole('alert')).toHaveTextContent('AI služba neodpověděla včas')
    await user.click(button('Odeslat'))
    expect(await screen.findByRole('region', { name: 'Návrh' })).toBeInTheDocument()
  })
})

describe('push-to-talk', () => {
  it('fills the editable text and does not send it to the AI', async () => {
    const { calls } = useAiBackend()
    const user = renderApp('/ai')

    await record()

    await waitFor(async () => expect(await textField()).toHaveValue(command))
    await isIdle()
    expect(media.state.isMicrophoneReleased()).toBe(true)
    expect(calls).toEqual(['transcribe'])

    await user.type(await textField(), ' Hned.')
    await user.click(button('Odeslat'))
    await screen.findByRole('region', { name: 'Návrh' })
    expect(calls).toEqual(['transcribe', `interpret ${command} Hned.`])
  })

  it('stops by itself at the time limit', async () => {
    const { calls } = useAiBackend()
    const setTimer = vi.spyOn(globalThis, 'setTimeout')
    renderApp('/ai')
    await hold()
    speakFor(60_000)

    const [reachLimit] = setTimer.mock.calls.find(([, delay]) => delay === 60_000) ?? []
    act(() => (reachLimit as () => void)())

    await waitFor(() => expect(calls).toEqual(['transcribe']))
    expect(media.state.isMicrophoneReleased()).toBe(true)
  })

  it.each([
    ['short', 100, 4096, 'příliš krátká'],
    ['empty', 2000, 200, 'příliš krátká'],
    ['large', 2000, 2 * 1024 * 1024 + 1, 'příliš velká'],
  ])('does not send a %s recording', async (_, duration, bytes, explanation) => {
    const { calls } = useAiBackend()
    media.state.audioBytes = bytes
    renderApp('/ai')

    await hold()
    speakFor(duration)
    await release()

    expect(await screen.findByRole('alert')).toHaveTextContent(explanation)
    expect(media.state.isMicrophoneReleased()).toBe(true)
    expect(calls).toEqual([])
  })

  it.each([
    [
      'released outside the button',
      async () => fireEvent.pointerUp(await microphone(), { clientX: 500 }),
    ],
    ['interrupted by the browser', async () => fireEvent.pointerCancel(await microphone())],
    ['the window loses focus', async () => fireEvent.blur(window)],
  ])('throws the recording away when %s', async (_, cancel) => {
    const { calls } = useAiBackend()
    renderApp('/ai')
    await hold()
    speakFor(2000)

    await cancel()

    await isIdle()
    expect(media.state.isMicrophoneReleased()).toBe(true)
    // The recorder still delivers the data after this.
    await act(() => new Promise((resolve) => setTimeout(resolve, 20)))
    expect(calls).toEqual([])
  })

  it('does not record when the button is released during the permission request', async () => {
    let allow = () => {}
    media.state.requestMicrophone = () => new Promise((resolve) => (allow = resolve))
    const { calls } = useAiBackend()
    renderApp('/ai')

    fireEvent.pointerDown(await microphone(), { button: 0, isPrimary: true })
    await screen.findByText('Čekám na mikrofon…')
    await release()
    await act(async () => allow())

    expect(await screen.findByRole('alert')).toHaveTextContent('Mikrofon je připravený')
    expect(media.state.recorders).toEqual([])
    expect(media.state.tracks).toHaveLength(1)
    expect(media.state.isMicrophoneReleased()).toBe(true)
    expect(calls).toEqual([])
  })

  it('leaves the text input usable when the microphone is denied or unsupported', async () => {
    useAiBackend()
    media.state.requestMicrophone = () =>
      Promise.reject(new DOMException('denied', 'NotAllowedError'))
    const user = renderApp('/ai')

    fireEvent.pointerDown(await microphone(), { button: 0, isPrimary: true })
    expect(await screen.findByRole('alert')).toHaveTextContent('Přístup k mikrofonu je zakázaný')

    vi.stubGlobal('MediaRecorder', undefined)
    fireEvent.pointerDown(await microphone(), { button: 0, isPrimary: true })
    expect(await screen.findByRole('alert')).toHaveTextContent('neumí nahrávat zvuk')

    await send(user)
    expect(await screen.findByRole('region', { name: 'Návrh' })).toBeInTheDocument()
  })

  it.each([
    [413, 'Nahrávka je příliš velká'],
    [415, 'Formát nahrávky není podporovaný'],
    [422, 'není slyšet žádný povel'],
    [429, 'Příliš mnoho pokusů'],
    [502, 'AI služba teď nefunguje'],
  ])('explains a failed transcription with status %i', async (status, explanation) => {
    useAiBackend()
    server.use(http.post('/api/ai/commands/transcribe', () => new HttpResponse(null, { status })))
    renderApp('/ai')

    await record()

    expect(await screen.findByRole('alert')).toHaveTextContent(explanation)
    expect(await microphone()).toBeEnabled()
  })

  it('releases the microphone on logout and ignores the recording', async () => {
    const { calls } = useAiBackend()
    const user = renderApp('/ai')
    await hold()

    await user.click(button(`Účet ${testUser.userName}`))
    await user.click(button('Odhlásit se'))

    await screen.findByRole('heading', { name: 'Přihlášení' })
    expect(media.state.isMicrophoneReleased()).toBe(true)
    expect(calls).toEqual([])
  })
})

describe('reading the proposal aloud', () => {
  it('starts once by itself and can be repeated', async () => {
    useAiBackend()
    const user = renderApp('/ai')

    await send(user)
    await screen.findByRole('region', { name: 'Návrh' })

    expect(media.state.spoken).toHaveLength(1)
    expect(media.state.spoken[0]).toMatchObject({
      text: `Chystám se vytvořit zakázku ${jobName}. Potvrď vytvoření zakázky, nebo návrh zruš.`,
      lang: 'cs-CZ',
      voice: { lang: 'cs-CZ' },
    })
    await user.click(button('Přečíst nahlas'))
    expect(media.state.spoken).toHaveLength(2)
  })

  it.each([
    ['recording', async () => hold()],
    ['confirming', async (user: UserEvent) => user.click(button('Potvrdit'))],
    ['cancelling', async (user: UserEvent) => user.click(button('Zrušit'))],
    [
      'leaving',
      async (user: UserEvent) => user.click(screen.getByRole('link', { name: 'Zakázky' })),
    ],
  ])('stops when %s', async (_, action) => {
    useAiBackend()
    const user = renderApp('/ai')
    await send(user)
    await screen.findByRole('region', { name: 'Návrh' })
    media.stopSpeaking.mockClear()

    await action(user)

    expect(media.stopSpeaking).toHaveBeenCalled()
  })

  it('is optional: without a Czech voice or permission the proposal still works', async () => {
    useAiBackend()
    const user = renderApp('/ai')
    await send(user)
    await screen.findByRole('region', { name: 'Návrh' })

    act(() => media.state.spoken[0]?.onerror?.())
    expect(screen.getByText(/Zkus Přečíst nahlas/)).toBeInTheDocument()

    media.state.voices = [{ lang: 'en-US' }]
    await user.click(button('Přečíst nahlas'))
    expect(screen.getByText(/nemá český hlas/)).toBeInTheDocument()
    expect(media.state.spoken).toHaveLength(1)

    await user.click(button('Potvrdit'))
    expect(await screen.findByRole('link', { name: 'Otevřít zakázku' })).toBeInTheDocument()
  })
})
