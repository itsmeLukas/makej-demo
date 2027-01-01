import { Navigate, Route, Routes } from 'react-router'
import { AiCommandPage } from '../features/aiCommands/AiCommandPage'
import { AuthProvider } from '../features/auth/AuthProvider'
import { LoginPage } from '../features/auth/LoginPage'
import { RequireAuth } from '../features/auth/RequireAuth'
import { EditJobPage } from '../features/jobs/EditJobPage'
import { JobDetailPage } from '../features/jobs/JobDetailPage'
import { JobListPage } from '../features/jobs/JobListPage'
import { NewJobPage } from '../features/jobs/NewJobPage'
import { EditJobTaskPage } from '../features/jobTasks/EditJobTaskPage'
import { NewJobTaskPage } from '../features/jobTasks/NewJobTaskPage'
import { AppLayout } from './AppLayout'
import { NotFoundPage } from './NotFoundPage'

export function App() {
  return (
    <AuthProvider>
      <Routes>
        <Route element={<AppLayout />}>
          <Route path="login" element={<LoginPage />} />
          <Route element={<RequireAuth />}>
            <Route index element={<Navigate to="/jobs" replace />} />
            <Route path="jobs">
              <Route index element={<JobListPage />} />
              <Route path="new" element={<NewJobPage />} />
              <Route path=":jobId" element={<JobDetailPage />} />
              <Route path=":jobId/edit" element={<EditJobPage />} />
              <Route path=":jobId/tasks/new" element={<NewJobTaskPage />} />
              <Route path=":jobId/tasks/:taskId/edit" element={<EditJobTaskPage />} />
            </Route>
            <Route path="ai" element={<AiCommandPage />} />
            <Route path="*" element={<NotFoundPage />} />
          </Route>
        </Route>
      </Routes>
    </AuthProvider>
  )
}
