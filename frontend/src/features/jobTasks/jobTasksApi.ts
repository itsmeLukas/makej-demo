import { api } from '../../api/client'

/** Values match the backend enum, which the API returns as PascalCase strings. */
export const JobTaskStatus = {
  Pending: 'Pending',
  InProgress: 'InProgress',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
} as const
export type JobTaskStatus = (typeof JobTaskStatus)[keyof typeof JobTaskStatus]

export interface JobTask {
  id: string
  name: string
  /** Date without time, e.g. "2026-12-28". */
  dueDate: string | null
  status: JobTaskStatus
  assigneeId: string | null
  createdAt: string
}

export interface JobTaskInput {
  name: string
  dueDate: string | null
  assigneeId: string | null
}

export async function createJobTask(jobId: string, input: JobTaskInput): Promise<void> {
  await api.post(`/jobs/${jobId}/tasks`, input)
}

/**
 * Replaces the whole task, so every editable field is always sent. A PUT without `assigneeId`
 * would remove the assignment.
 */
export async function updateJobTask(
  jobId: string,
  taskId: string,
  input: JobTaskInput,
): Promise<void> {
  await api.put(`/jobs/${jobId}/tasks/${taskId}`, input)
}

export async function completeJobTask(jobId: string, taskId: string): Promise<void> {
  await api.put(`/jobs/${jobId}/tasks/${taskId}/complete`)
}
