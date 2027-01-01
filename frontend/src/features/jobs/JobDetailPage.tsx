import { useState } from 'react'
import { Link } from 'react-router'
import { describeError } from '../../api/errors'
import { Alert } from '../../shared/Alert'
import { ButtonLink } from '../../shared/ButtonLink'
import { LoadingState } from '../../shared/LoadingState'
import { useLoad } from '../../shared/useLoad'
import { formatCrewMember, getCrewMembers } from '../crew/crewApi'
import { completeJobTask, JobTaskStatus, type JobTask } from '../jobTasks/jobTasksApi'
import { JobTaskItem } from '../jobTasks/JobTaskItem'
import styles from './JobDetailPage.module.css'
import { JobLoadError } from './JobLoadError'
import { useJob } from './useJob'

export function JobDetailPage() {
  const { jobId, state, reload } = useJob()
  const { state: crew } = useLoad(getCrewMembers)
  const [actionError, setActionError] = useState<string | null>(null)

  async function handleComplete(taskId: string) {
    setActionError(null)
    try {
      await completeJobTask(jobId, taskId)
    } catch (failure) {
      setActionError(`Úkol se nepodařilo dokončit. ${describeError(failure)}`)
      throw failure
    } finally {
      // Also after a failure: 404 and 409 mean that the screen shows outdated data.
      reload()
    }
  }

  /** The job stays usable without the crew, only the names are missing. */
  function describeAssignee({ assigneeId }: JobTask): string | null {
    if (!assigneeId || crew.status === 'loading') return null
    const member =
      crew.status === 'success' ? crew.data.find(({ id }) => id === assigneeId) : undefined
    return member ? formatCrewMember(member) : 'Jméno pracovníka se nepodařilo načíst'
  }

  if (state.status === 'loading') return <LoadingState />
  if (state.status === 'error') return <JobLoadError error={state.error} onRetry={reload} />

  const job = state.data

  return (
    <div className={styles.page}>
      <Link to="/jobs">← Zakázky</Link>
      <div className={styles.heading}>
        <h1>{job.name}</h1>
        {job.description && <p className={styles.description}>{job.description}</p>}
        <div>
          <ButtonLink to="edit" variant="quiet">
            Upravit zakázku
          </ButtonLink>
        </div>
      </div>
      <section className={styles.tasks} aria-labelledby="tasks-heading">
        <h2 id="tasks-heading">Úkoly</h2>
        {actionError && <Alert>{actionError}</Alert>}
        {job.jobTasks.length === 0 ? (
          <p>Zakázka zatím nemá žádné úkoly.</p>
        ) : (
          <>
            <TaskProgress tasks={job.jobTasks} />
            <ul className={styles.list}>
              {job.jobTasks.map((task) => (
                <JobTaskItem
                  key={task.id}
                  task={task}
                  assignee={describeAssignee(task)}
                  onComplete={handleComplete}
                />
              ))}
            </ul>
          </>
        )}
        <div>
          <ButtonLink to="tasks/new">Přidat úkol</ButtonLink>
        </div>
      </section>
    </div>
  )
}

/** Cancelled tasks do not count, so a job with one cancelled task can still reach 100 %. */
function TaskProgress({ tasks }: { tasks: JobTask[] }) {
  const relevant = tasks.filter((task) => task.status !== JobTaskStatus.Cancelled)
  if (relevant.length === 0) return null

  const completed = relevant.filter((task) => task.status === JobTaskStatus.Completed).length

  return (
    <div className={styles.progress}>
      <p>
        Hotovo {completed} z {relevant.length}
      </p>
      <progress value={completed} max={relevant.length} aria-label="Postup zakázky" />
    </div>
  )
}
