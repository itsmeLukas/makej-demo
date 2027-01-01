import { useEffect, useRef, useState, type FormEvent } from 'react'
import { describeError } from '../../api/errors'
import { Alert } from '../../shared/Alert'
import { Button } from '../../shared/Button'
import { ButtonLink } from '../../shared/ButtonLink'
import formStyles from '../../shared/Form.module.css'
import { TextAreaField } from '../../shared/TextAreaField'
import {
  cancelAiProposal,
  confirmAiProposal,
  interpretCommand,
  transcribeCommand,
} from './aiCommandsApi'
import styles from './AiCommandPage.module.css'
import { AiProposalCard } from './AiProposalCard'
import {
  activityLabels,
  describeCancelError,
  describeConfirmError,
  describeProposal,
  isProposalGone,
  outcomeMessages,
} from './messages'
import { MicrophoneButton } from './MicrophoneButton'
import type { AiProposal } from './models/AiProposal'
import { CommandOutcome } from './models/CommandOutcome'
import { useSpeech } from './useSpeech'
import { useVoiceRecorder } from './useVoiceRecorder'

// Same limit as InterpretCommandRequest.
const TEXT_MAX_LENGTH = 2000

type Operation = 'transcribing' | 'interpreting' | 'confirming' | 'cancelling'

interface Message {
  tone: 'error' | 'info'
  text: string
}

export function AiCommandPage() {
  const [text, setText] = useState('')
  const [textError, setTextError] = useState<string>()
  const [operation, setOperation] = useState<Operation | null>(null)
  const [message, setMessage] = useState<Message | null>(null)
  const [proposal, setProposal] = useState<AiProposal | null>(null)
  const [createdJob, setCreatedJob] = useState<{ id: string; name: string } | null>(null)
  const speech = useSpeech()
  const recorder = useVoiceRecorder({
    onRecorded: handleRecorded,
    onProblem: showError,
  })

  // Leaving the page or logging out cancels the running AI request and everything after it.
  const pageRequests = useRef(new AbortController())
  useEffect(() => {
    const controller = new AbortController()
    pageRequests.current = controller
    return () => controller.abort()
  }, [])

  const activity = operation ?? (recorder.status === 'idle' ? null : recorder.status)
  const busy = activity !== null

  function showError(errorText: string) {
    setMessage({ tone: 'error', text: errorText })
  }

  function clearResults() {
    speech.stop()
    setTextError(undefined)
    setMessage(null)
    setCreatedJob(null)
  }

  function handleRecordingStart() {
    clearResults()
    void recorder.start()
  }

  /** The transcript only fills the text field. The user checks it and sends it. */
  async function handleRecorded(audio: Blob) {
    const { signal } = pageRequests.current
    setOperation('transcribing')
    try {
      const transcript = await transcribeCommand(audio, signal)
      if (signal.aborted) return
      setText(transcript)
      setMessage({ tone: 'info', text: 'Zkontroluj přepis, případně ho uprav, a odešli ho.' })
    } catch (failure) {
      if (signal.aborted) return
      showError(describeError(failure))
    }
    setOperation(null)
  }

  async function handleSubmit(event: FormEvent) {
    event.preventDefault()
    clearResults()

    const command = text.trim()
    if (!command) {
      setTextError('Napiš nebo nadiktuj povel.')
      return
    }
    if (command.length > TEXT_MAX_LENGTH) {
      setTextError(`Nejvýš ${TEXT_MAX_LENGTH} znaků.`)
      return
    }

    const { signal } = pageRequests.current
    // Only one proposal can wait for confirmation, so the previous one is cancelled first.
    if (proposal && !(await discardProposal(proposal))) {
      setOperation(null)
      return
    }
    if (signal.aborted) return

    setOperation('interpreting')
    try {
      const response = await interpretCommand(command, signal)
      if (signal.aborted) return
      if (response.outcome === CommandOutcome.CreateJob) {
        setProposal(response)
        speech.speak(describeProposal(response))
      } else {
        setMessage({ tone: 'info', text: outcomeMessages[response.outcome] })
      }
    } catch (failure) {
      if (signal.aborted) return
      showError(describeError(failure))
    }
    setOperation(null)
  }

  async function handleConfirm({ proposalId, name }: AiProposal) {
    clearResults()
    setOperation('confirming')
    try {
      const { createdEntityId } = await confirmAiProposal(proposalId)
      setProposal(null)
      setText('')
      setCreatedJob({ id: createdEntityId, name })
    } catch (failure) {
      if (isProposalGone(failure)) setProposal(null)
      showError(describeConfirmError(failure))
    }
    setOperation(null)
  }

  async function handleCancel(current: AiProposal) {
    clearResults()
    await discardProposal(current)
    setOperation(null)
  }

  /** Returns false when the proposal was not cancelled; the user has to see why first. */
  async function discardProposal({ proposalId }: AiProposal): Promise<boolean> {
    setOperation('cancelling')
    try {
      await cancelAiProposal(proposalId)
      setProposal(null)
      return true
    } catch (failure) {
      if (isProposalGone(failure)) setProposal(null)
      showError(describeCancelError(failure))
      return false
    }
  }

  return (
    <div className={styles.page}>
      <h1>AI asistent</h1>
      <div className={styles.voice}>
        <MicrophoneButton
          recording={recorder.status === 'recording'}
          disabled={operation !== null}
          onStart={handleRecordingStart}
          onStop={recorder.stop}
          onCancel={recorder.cancel}
        />
        <output>
          {activity ? activityLabels[activity] : 'Podrž mikrofon a řekni, jakou zakázku vytvořit.'}
        </output>
      </div>
      {message && <Alert tone={message.tone}>{message.text}</Alert>}
      {createdJob && (
        <>
          <Alert tone="info">Zakázka {createdJob.name} je vytvořená.</Alert>
          <div className={formStyles.actions}>
            <ButtonLink to={`/jobs/${createdJob.id}`}>Otevřít zakázku</ButtonLink>
            <ButtonLink to="/jobs" variant="quiet">
              Seznam zakázek
            </ButtonLink>
          </div>
        </>
      )}
      {proposal && (
        <AiProposalCard
          key={proposal.proposalId}
          proposal={proposal}
          busy={busy}
          speechProblem={speech.problem}
          onConfirm={() => handleConfirm(proposal)}
          onCancel={() => handleCancel(proposal)}
          onRead={() => speech.speak(describeProposal(proposal))}
        />
      )}
      <form className={formStyles.form} onSubmit={handleSubmit} noValidate>
        <TextAreaField
          label="Povel"
          rows={3}
          placeholder="Vytvoř zakázku Rekonstrukce koupelny u Nováků."
          value={text}
          readOnly={busy}
          error={textError}
          onChange={(event) => setText(event.target.value)}
        />
        <div className={formStyles.actions}>
          <Button type="submit" disabled={busy}>
            Odeslat
          </Button>
        </div>
      </form>
    </div>
  )
}
