export type ApiErrorKind =
  | 'network'
  | 'unauthorized'
  | 'rateLimited'
  | 'validation'
  | 'badRequest'
  | 'notFound'
  | 'conflict'
  | 'tooLarge'
  | 'unsupportedFormat'
  | 'noSpeech'
  | 'aiFailed'
  | 'aiTimeout'
  | 'server'

/** The only error type the API client throws, apart from cancelled requests. */
export class ApiError extends Error {
  readonly kind: ApiErrorKind
  /** First message per field, keyed in camelCase to match request properties. */
  readonly fieldErrors: Readonly<Record<string, string>>

  constructor(kind: ApiErrorKind, fieldErrors: Record<string, string> = {}) {
    super(`API request failed: ${kind}`)
    this.name = 'ApiError'
    this.kind = kind
    this.fieldErrors = fieldErrors
  }
}

export function isApiError(error: unknown, kind: ApiErrorKind): boolean {
  return error instanceof ApiError && error.kind === kind
}

const messages: Record<ApiErrorKind, string> = {
  network: 'Nepodařilo se spojit se serverem. Zkontroluj, že aplikace běží, a zkus to znovu.',
  unauthorized: 'Přihlášení vypršelo. Přihlas se prosím znovu.',
  rateLimited: 'Příliš mnoho pokusů. Počkej minutu a zkus to znovu.',
  validation: 'Některé údaje nejsou v pořádku. Zkontroluj formulář.',
  badRequest: 'Požadavek se nepodařilo ověřit. Zkus to prosím znovu.',
  notFound: 'Záznam neexistuje.',
  conflict: 'Změnu nejde provést, protože se záznam mezitím změnil.',
  tooLarge: 'Nahrávka je příliš velká. Zkus kratší povel, nebo ho napiš.',
  unsupportedFormat: 'Formát nahrávky není podporovaný. Zkus jiný prohlížeč, nebo povel napiš.',
  noSpeech: 'V nahrávce není slyšet žádný povel. Zkus to znovu, nebo ho napiš.',
  aiFailed: 'AI služba teď nefunguje správně. Zkus to za chvíli znovu.',
  aiTimeout: 'AI služba neodpověděla včas. Zkus to prosím znovu.',
  server: 'Na serveru se něco pokazilo. Zkus to prosím znovu.',
}

export function describeError(error: unknown): string {
  return messages[error instanceof ApiError ? error.kind : 'server']
}
