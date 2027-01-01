import { useState } from 'react'
import { Link } from 'react-router'
import { Badge } from '../../shared/Badge'
import { Chevron } from '../../shared/Chevron'
import { formatDate } from '../../shared/formatDate'
import { isDueSoon } from './isDueSoon'
import { JobTaskStatus, type JobTask } from './jobTasksApi'
import styles from './JobTaskItem.module.css'

const statusLabels: Record<JobTaskStatus, string | null> = {
  [JobTaskStatus.Pending]: null,
  [JobTaskStatus.InProgress]: 'Rozpracováno',
  [JobTaskStatus.Completed]: 'Dokončeno',
  [JobTaskStatus.Cancelled]: 'Zrušeno',
}

interface JobTaskItemProps {
  task: JobTask
  assignee: string | null
  /** Rejects when the task could not be completed. */
  onComplete: (taskId: string) => Promise<void>
}

export function JobTaskItem({ task, assignee, onComplete }: JobTaskItemProps) {
  const [pending, setPending] = useState(false)
  const isOpen = task.status === JobTaskStatus.Pending || task.status === JobTaskStatus.InProgress
  const statusLabel = statusLabels[task.status]

  async function handleComplete() {
    setPending(true)
    try {
      await onComplete(task.id)
      // Stays pending until the reloaded task replaces the button.
    } catch {
      setPending(false)
    }
  }

  return (
    <li className={styles.item}>
      {isOpen ? (
        <button
          type="button"
          className={styles.complete}
          aria-label={`Dokončit úkol ${task.name}`}
          disabled={pending}
          onClick={handleComplete}
        >
          <span className={styles.circle} />
        </button>
      ) : (
        <span className={styles.complete} aria-hidden="true">
          {task.status === JobTaskStatus.Completed && (
            <svg viewBox="0 0 24 24" className={styles.check}>
              <circle cx="12" cy="12" r="11" />
              <path d="m7 12.5 3.5 3.5L17 9" />
            </svg>
          )}
        </span>
      )}
      <div className={styles.details}>
        <div className={styles.text}>
          <Link to={`tasks/${task.id}/edit`} className={isOpen ? styles.name : styles.closedName}>
            {task.name}
          </Link>
          {assignee && <span className={styles.note}>{assignee}</span>}
          {statusLabel && <span className={styles.note}>{statusLabel}</span>}
        </div>
        {task.dueDate && (
          <Badge tone={isOpen && isDueSoon(task.dueDate) ? 'accent' : 'muted'}>
            Do {formatDate(task.dueDate)}
          </Badge>
        )}
      </div>
      <Chevron />
    </li>
  )
}
