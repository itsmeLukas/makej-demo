import { useNavigate } from 'react-router'
import styles from '../../shared/Form.module.css'
import { LoadingState } from '../../shared/LoadingState'
import { JobForm } from './JobForm'
import { JobLoadError } from './JobLoadError'
import { updateJob, type JobInput } from './jobsApi'
import { useJob } from './useJob'

export function EditJobPage() {
  const { jobId, state, reload } = useJob()
  const navigate = useNavigate()
  const detailPath = `/jobs/${jobId}`

  async function handleSubmit(input: JobInput) {
    await updateJob(jobId, input)
    await navigate(detailPath, { replace: true })
  }

  if (state.status === 'loading') return <LoadingState />
  if (state.status === 'error') return <JobLoadError error={state.error} onRetry={reload} />

  return (
    <div className={styles.form}>
      <h1>Upravit zakázku</h1>
      <JobForm
        initial={state.data}
        submitLabel="Uložit změny"
        cancelTo={detailPath}
        onSubmit={handleSubmit}
      />
    </div>
  )
}
