import type { CommandOutcome } from './CommandOutcome'

/** A job validated by the server. It is not created until the user confirms the proposal. */
export interface AiProposal {
  outcome: typeof CommandOutcome.CreateJob
  proposalId: string
  name: string
  description: string | null
  /** UTC timestamp. */
  expiresAt: string
}
