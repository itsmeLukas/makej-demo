import { useCallback } from 'react'
import { useParams } from 'react-router'
import { useLoad } from '../../shared/useLoad'
import { getJob } from './jobsApi'

/** Loads the job from the `:jobId` route parameter. */
export function useJob() {
  const { jobId = '' } = useParams()
  const load = useCallback((signal: AbortSignal) => getJob(jobId, signal), [jobId])
  return { jobId, ...useLoad(load) }
}
