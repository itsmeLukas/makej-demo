import { api } from '../../api/client'
import type { JobTask } from '../jobTasks/jobTasksApi'

/** Values match the backend enum, which the API returns as PascalCase strings. */
export const JobStatus = {
  Active: 'Active',
  Completed: 'Completed',
  Cancelled: 'Cancelled',
} as const
export type JobStatus = (typeof JobStatus)[keyof typeof JobStatus]

export interface JobSummary {
  id: string
  name: string
  description: string | null
  status: JobStatus
  createdAt: string
}

export interface JobDetail extends JobSummary {
  jobTasks: JobTask[]
}

export interface JobInput {
  name: string
  description: string | null
}

export async function getJobs(signal?: AbortSignal): Promise<JobSummary[]> {
  const response = await api.get<JobSummary[]>('/jobs', { signal })
  return response.data
}

export async function getJob(jobId: string, signal?: AbortSignal): Promise<JobDetail> {
  const response = await api.get<JobDetail>(`/jobs/${jobId}`, { signal })
  return response.data
}

export async function createJob(input: JobInput): Promise<JobSummary> {
  const response = await api.post<JobSummary>('/jobs', input)
  return response.data
}

/** Replaces the whole job, so both fields are always sent. */
export async function updateJob(jobId: string, input: JobInput): Promise<void> {
  await api.put(`/jobs/${jobId}`, input)
}
