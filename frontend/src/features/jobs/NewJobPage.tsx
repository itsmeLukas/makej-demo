import { useNavigate } from 'react-router'
import styles from '../../shared/Form.module.css'
import { JobForm } from './JobForm'
import { createJob, type JobInput } from './jobsApi'

export function NewJobPage() {
  const navigate = useNavigate()

  async function handleSubmit(input: JobInput) {
    const job = await createJob(input)
    // Replaces the form in history, so Back does not lead to creating the job again.
    await navigate(`/jobs/${job.id}`, { replace: true })
  }

  return (
    <div className={styles.form}>
      <h1>Nová zakázka</h1>
      <JobForm submitLabel="Vytvořit zakázku" cancelTo="/jobs" onSubmit={handleSubmit} />
    </div>
  )
}
