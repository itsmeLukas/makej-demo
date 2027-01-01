import { Link, useNavigate, useParams } from 'react-router'
import { ErrorState } from '../../shared/ErrorState'
import styles from '../../shared/Form.module.css'
import { LoadingState } from '../../shared/LoadingState'
import { useLoad } from '../../shared/useLoad'
import { getCrewMembers } from '../crew/crewApi'
import { JobLoadError } from '../jobs/JobLoadError'
import { useJob } from '../jobs/useJob'
import { JobTaskForm } from './JobTaskForm'
import { updateJobTask, type JobTaskInput } from './jobTasksApi'

/** The API has no endpoint for a single task, so the task comes from the job detail. */
export function EditJobTaskPage() {
  const { taskId = '' } = useParams()
  const { jobId, state, reload } = useJob()
  const crew = useLoad(getCrewMembers)
  const navigate = useNavigate()
  const detailPath = `/jobs/${jobId}`

  async function handleSubmit(input: JobTaskInput) {
    await updateJobTask(jobId, taskId, input)
    await navigate(detailPath, { replace: true })
  }

  if (state.status === 'error') return <JobLoadError error={state.error} onRetry={reload} />
  // Without the crew the form could not show the current assignee and saving might remove it.
  if (crew.state.status === 'error') {
    return <ErrorState error={crew.state.error} onRetry={crew.reload} />
  }
  if (state.status === 'loading' || crew.state.status === 'loading') return <LoadingState />

  const task = state.data.jobTasks.find(({ id }) => id === taskId)
  if (!task) {
    return (
      <>
        <h1>Úkol nenalezen</h1>
        <p>
          V této zakázce takový úkol není. <Link to={detailPath}>Zpět na zakázku</Link>
        </p>
      </>
    )
  }

  return (
    <div className={styles.form}>
      <h1>Upravit úkol</h1>
      <p>Zakázka: {state.data.name}</p>
      <JobTaskForm
        initial={task}
        crewMembers={crew.state.data}
        submitLabel="Uložit změny"
        cancelTo={detailPath}
        onSubmit={handleSubmit}
      />
    </div>
  )
}
