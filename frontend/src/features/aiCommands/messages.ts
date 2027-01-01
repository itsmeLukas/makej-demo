import { describeError, isApiError } from '../../api/errors'
import type { AiProposal } from './models/AiProposal'
import { CommandOutcome } from './models/CommandOutcome'
import type { RejectedOutcome } from './models/InterpretCommandResponse'

export const activityLabels = {
  requesting: 'Čekám na mikrofon…',
  recording: 'Nahrávám, mluv. Uvolněním nahrávání ukončíš.',
  transcribing: 'Přepisuji nahrávku…',
  interpreting: 'Připravuji návrh…',
  confirming: 'Vytvářím zakázku…',
  cancelling: 'Ruším návrh…',
}

export const outcomeMessages: Record<RejectedOutcome, string> = {
  [CommandOutcome.NeedsClarification]:
    'Z povelu není jasné, jak se má zakázka jmenovat. Doplň název a odešli ho znovu.',
  [CommandOutcome.Unsupported]:
    'Tohle asistent neumí, zatím jen zakládá zakázky. Uprav povel a odešli ho znovu.',
  [CommandOutcome.MultipleActions]:
    'Povel obsahuje víc akcí najednou. Nech v něm jen jednu a odešli ho znovu.',
}

/** The sentence read aloud. A fixed template with the name returned by the server. */
export function describeProposal({ name }: AiProposal): string {
  return `Chystám se vytvořit zakázku ${name}. Potvrď vytvoření zakázky, nebo návrh zruš.`
}

/** The proposal does not exist or is already closed, so it can never be confirmed. */
export function isProposalGone(error: unknown): boolean {
  return isApiError(error, 'notFound') || isApiError(error, 'conflict')
}

export function describeConfirmError(error: unknown): string {
  if (isProposalGone(error)) {
    return 'Návrh už nejde potvrdit, protože vypršel nebo byl zrušen. Odešli povel znovu.'
  }
  // The request may have reached the server, so nobody knows whether the job exists.
  if (isApiError(error, 'network') || isApiError(error, 'server')) {
    return (
      'Nevíme, jestli zakázka vznikla, protože server neodpověděl správně. Potvrď návrh znovu, ' +
      'druhá zakázka tím nevznikne. Nebo se podívej do seznamu zakázek.'
    )
  }
  return describeError(error)
}

export function describeCancelError(error: unknown): string {
  // The API refuses to cancel only a proposal that has already been confirmed.
  if (isApiError(error, 'conflict')) {
    return 'Návrh už nejde zrušit, protože byl potvrzen. Zakázku najdeš v seznamu zakázek.'
  }
  if (isApiError(error, 'notFound')) return 'Návrh už neexistuje. Odešli povel znovu.'
  return `Návrh se nepodařilo zrušit. ${describeError(error)}`
}
