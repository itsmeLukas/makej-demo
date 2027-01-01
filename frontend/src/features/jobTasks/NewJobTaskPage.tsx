import { useNavigate } from 'react-router'
import { ErrorState } from '../../shared/ErrorState'
import styles from '../../shared/Form.module.css'
import { LoadingState } from '../../shared/LoadingState'
import { useLoad } from '../../shared/useLoad'
import { getCrewMembers } from '../crew/crewApi'
import { JobLoadError } from '../jobs/JobLoadError'
import { useJob } from '../jobs/useJob'
import { JobTaskForm } from './JobTaskForm'
import { createJobTask, type JobTaskInput } from './jobTasksApi'

export function NewJobTaskPage() {
  const { jobId, state, reload } = useJob()
  const crew = useLoad(getCrewMembers)
  const navigate = useNavigate()
  const detailPath = `/jobs/${jobId}`

  async function handleSubmit(input: JobTaskInput) {
    await createJobTask(jobId, input)
    await navigate(detailPath, { replace: true })
  }

  if (state.status === 'error') return <JobLoadError error={state.error} onRetry={reload} />
  if (crew.state.status === 'error') {
    return <ErrorState error={crew.state.error} onRetry={crew.reload} />
  }
  if (state.status === 'loading' || crew.state.status === 'loading') return <LoadingState />

  return (
    <div className={styles.form}>
      <h1>Nový úkol</h1>
      <p>Zakázka: {state.data.name}</p>
      <JobTaskForm
        crewMembers={crew.state.data}
        submitLabel="Přidat úkol"
        cancelTo={detailPath}
        onSubmit={handleSubmit}
      />
    </div>
  )
}
