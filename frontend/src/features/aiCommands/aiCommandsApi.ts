import { api } from '../../api/client'
import type { ConfirmAiProposalResponse } from './models/ConfirmAiProposalResponse'
import type { InterpretCommandResponse } from './models/InterpretCommandResponse'
import type { TranscribeCommandResponse } from './models/TranscribeCommandResponse'

// Longer than the 15 s the backend waits for the speech-to-text provider.
const TRANSCRIBE_TIMEOUT_MS = 25_000

export async function transcribeCommand(audio: Blob, signal: AbortSignal): Promise<string> {
  const form = new FormData()
  form.append('audio', audio)

  const response = await api.post<TranscribeCommandResponse>('/ai/commands/transcribe', form, {
    signal,
    timeout: TRANSCRIBE_TIMEOUT_MS,
  })
  return response.data.text
}

export async function interpretCommand(
  text: string,
  signal: AbortSignal,
): Promise<InterpretCommandResponse> {
  const response = await api.post<InterpretCommandResponse>(
    '/ai/commands/interpret',
    { text },
    { signal },
  )
  return response.data
}

/** Safe to repeat: confirming the same proposal again returns the job created the first time. */
export async function confirmAiProposal(proposalId: string): Promise<ConfirmAiProposalResponse> {
  const response = await api.post<ConfirmAiProposalResponse>(`/ai/proposals/${proposalId}/confirm`)
  return response.data
}

export async function cancelAiProposal(proposalId: string): Promise<void> {
  await api.post(`/ai/proposals/${proposalId}/cancel`)
}
