import { Link } from 'react-router'
import { Badge } from '../../shared/Badge'
import { ButtonLink } from '../../shared/ButtonLink'
import { Chevron } from '../../shared/Chevron'
import { ErrorState } from '../../shared/ErrorState'
import { LoadingState } from '../../shared/LoadingState'
import { useLoad } from '../../shared/useLoad'
import { getJobs, JobStatus, type JobSummary } from './jobsApi'
import styles from './JobListPage.module.css'

export function JobListPage() {
  const { state, reload } = useLoad(getJobs)

  return (
    <div className={styles.page}>
      <h1>Zakázky</h1>
      {state.status === 'loading' && <LoadingState />}
      {state.status === 'error' && <ErrorState error={state.error} onRetry={reload} />}
      {state.status === 'success' && <JobList jobs={state.data} />}
    </div>
  )
}

function JobList({ jobs }: { jobs: JobSummary[] }) {
  if (jobs.length === 0) {
    return (
      <div className={styles.empty}>
        <p>Zatím tu není žádná zakázka.</p>
        <ButtonLink to="/jobs/new">Vytvořit první zakázku</ButtonLink>
      </div>
    )
  }

  return (
    <ul className={styles.list}>
      {jobs.map((job) => (
        <li key={job.id}>
          <Link to={`/jobs/${job.id}`} className={styles.card}>
            <span className={styles.text}>
              <span className={styles.name}>{job.name}</span>
              {job.description && <span className={styles.description}>{job.description}</span>}
            </span>
            {job.status === JobStatus.Completed && <Badge tone="muted">Dokončeno</Badge>}
            {job.status === JobStatus.Cancelled && <Badge tone="muted">Zrušeno</Badge>}
            <Chevron />
          </Link>
        </li>
      ))}
    </ul>
  )
}
