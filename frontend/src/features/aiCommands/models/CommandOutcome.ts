/** Values match the backend enum, which the API returns as PascalCase strings. */
export const CommandOutcome = {
  CreateJob: 'CreateJob',
  NeedsClarification: 'NeedsClarification',
  Unsupported: 'Unsupported',
  MultipleActions: 'MultipleActions',
} as const
export type CommandOutcome = (typeof CommandOutcome)[keyof typeof CommandOutcome]
