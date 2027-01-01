import type { AiProposal } from './AiProposal'
import type { CommandOutcome } from './CommandOutcome'

export type RejectedOutcome = Exclude<CommandOutcome, typeof CommandOutcome.CreateJob>

/** Only CreateJob comes with a proposal; the API returns null in its fields otherwise. */
export type InterpretCommandResponse = AiProposal | { outcome: RejectedOutcome }
