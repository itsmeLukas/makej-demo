import { useEffect, useId, useState } from 'react'
import { Alert } from '../../shared/Alert'
import { Badge } from '../../shared/Badge'
import { Button } from '../../shared/Button'
import formStyles from '../../shared/Form.module.css'
import styles from './AiProposalCard.module.css'
import type { AiProposal } from './models/AiProposal'

interface AiProposalCardProps {
  proposal: AiProposal
  busy: boolean
  speechProblem: string | null
  onConfirm: () => void
  onCancel: () => void
  onRead: () => void
}

/** Render with the proposal ID as `key`, so that a new proposal starts with its own expiration. */
export function AiProposalCard({
  proposal,
  busy,
  speechProblem,
  onConfirm,
  onCancel,
  onRead,
}: AiProposalCardProps) {
  const headingId = useId()
  const expired = useExpired(proposal.expiresAt)

  return (
    <section className={styles.card} aria-labelledby={headingId}>
      <div className={styles.heading}>
        <h2 id={headingId}>Návrh</h2>
        <Badge tone={expired ? 'muted' : 'accent'}>
          {expired ? 'Platnost vypršela' : 'Čeká na potvrzení'}
        </Badge>
      </div>
      <dl className={styles.details}>
        <dt>Akce</dt>
        <dd>Vytvořit zakázku</dd>
        <dt>Název</dt>
        <dd>{proposal.name}</dd>
        {proposal.description && (
          <>
            <dt>Popis</dt>
            <dd>{proposal.description}</dd>
          </>
        )}
      </dl>
      {expired && <p>Návrh už nejde potvrdit. Odešli povel znovu.</p>}
      {speechProblem && <Alert tone="info">{speechProblem}</Alert>}
      <div className={formStyles.actions}>
        <Button disabled={busy || expired} onClick={onConfirm}>
          Potvrdit
        </Button>
        <Button variant="quiet" disabled={busy} onClick={onCancel}>
          Zrušit
        </Button>
        <Button variant="quiet" disabled={busy || expired} onClick={onRead}>
          Přečíst nahlas
        </Button>
      </div>
    </section>
  )
}

/** Only informs the user in time, the server checks the expiration again. */
function useExpired(expiresAt: string): boolean {
  const [expired, setExpired] = useState(false)

  useEffect(() => {
    const timer = setTimeout(() => setExpired(true), Date.parse(expiresAt) - Date.now())
    return () => clearTimeout(timer)
  }, [expiresAt])

  return expired
}
