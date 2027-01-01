import { http, HttpResponse } from 'msw'
import type { CrewMember } from '../features/crew/crewApi'
import { JobTaskStatus, type JobTask, type JobTaskInput } from '../features/jobTasks/jobTasksApi'
import { JobStatus, type JobDetail, type JobInput } from '../features/jobs/jobsApi'
import { server } from './server'

export const testUser = { id: 'b6a6f5f0-0000-4000-8000-000000000001', userName: 'demo' }
export const testPassword = 'synthetic-test-password'

const createdAt = '2026-12-22T10:00:00Z'

export function buildTask(task: Partial<JobTask> = {}): JobTask {
  return {
    id: crypto.randomUUID(),
    name: 'Objednat dlažbu',
    dueDate: null,
    status: JobTaskStatus.Pending,
    assigneeId: null,
    createdAt,
    ...task,
  }
}

export function buildJob(job: Partial<JobDetail> = {}): JobDetail {
  return {
    id: crypto.randomUUID(),
    name: 'Rekonstrukce Novák',
    description: null,
    status: JobStatus.Active,
    createdAt,
    jobTasks: [],
    ...job,
  }
}

export function buildCrewMember(member: Partial<CrewMember> = {}): CrewMember {
  return { id: crypto.randomUUID(), name: 'Petr Svoboda', nickname: null, ...member }
}

const problem = (status: number) =>
  HttpResponse.json({ status }, { status, headers: { 'Content-Type': 'application/problem+json' } })

/**
 * Imitates the auth contract of the API: the CSRF token is bound to
 * the identity that requested it, so a token from before login or logout is rejected with 400.
 */
export function useFakeBackend({
  signedIn = false,
  jobs = [] as JobDetail[],
  crewMembers = [] as CrewMember[],
} = {}) {
  const state = {
    signedIn,
    tokenRequests: 0,
    jobs,
    /** Bodies of accepted writes, in order. */
    writes: [] as { method: string; path: string; body: unknown }[],
  }
  const validToken = () => (state.signedIn ? 'token-user' : 'token-anonymous')

  /** Returns the rejection the real API would send for a write, or null when it may proceed. */
  function rejectWrite(request: Request, { anonymous = false } = {}) {
    if (!anonymous && !state.signedIn) return problem(401)
    if (request.headers.get('X-CSRF-TOKEN') !== validToken()) return problem(400)
    return null
  }

  const noContent = () => new HttpResponse(null, { status: 204 })
  const findJob = (id: unknown) => state.jobs.find((job) => job.id === id)

  async function recordWrite<T>(request: Request): Promise<T> {
    const text = await request.text()
    const body = text ? JSON.parse(text) : null
    state.writes.push({ method: request.method, path: new URL(request.url).pathname, body })
    return body as T
  }

  /** Reads a task like the API: a missing `assigneeId` means null, an unknown one is rejected. */
  async function readTaskInput(request: Request): Promise<JobTaskInput | null> {
    const input = { assigneeId: null, ...((await request.clone().json()) as Partial<JobTaskInput>) }
    const isKnown = crewMembers.some(({ id }) => id === input.assigneeId)
    return input.assigneeId === null || isKnown ? (input as JobTaskInput) : null
  }

  server.use(
    http.get('/api/crew-members', () =>
      state.signedIn ? HttpResponse.json(crewMembers) : problem(401),
    ),
    http.get('/api/jobs', () => {
      if (!state.signedIn) return problem(401)
      // The list has no tasks (JSON leaves out undefined).
      return HttpResponse.json(state.jobs.map((job) => ({ ...job, jobTasks: undefined })))
    }),
    http.get('/api/jobs/:jobId', ({ params }) => {
      if (!state.signedIn) return problem(401)
      const job = findJob(params.jobId)
      return job ? HttpResponse.json(job) : problem(404)
    }),
    http.post('/api/jobs', async ({ request }) => {
      const rejection = rejectWrite(request)
      if (rejection) return rejection
      const job = buildJob(await recordWrite<JobInput>(request))
      state.jobs = [job, ...state.jobs]
      return HttpResponse.json(job, { status: 201 })
    }),
    http.put('/api/jobs/:jobId', async ({ request, params }) => {
      const rejection = rejectWrite(request)
      if (rejection) return rejection
      const job = findJob(params.jobId)
      if (!job) return problem(404)
      Object.assign(job, await recordWrite<JobInput>(request))
      return noContent()
    }),
    http.post('/api/jobs/:jobId/tasks', async ({ request, params }) => {
      const rejection = rejectWrite(request)
      if (rejection) return rejection
      const job = findJob(params.jobId)
      if (!job) return problem(404)
      const input = await readTaskInput(request)
      if (!input) return problem(400)
      await recordWrite(request)
      const task = buildTask(input)
      job.jobTasks.push(task)
      return HttpResponse.json({ ...task, jobId: job.id }, { status: 201 })
    }),
    http.put('/api/jobs/:jobId/tasks/:taskId', async ({ request, params }) => {
      const rejection = rejectWrite(request)
      if (rejection) return rejection
      const task = findJob(params.jobId)?.jobTasks.find(({ id }) => id === params.taskId)
      if (!task) return problem(404)
      const input = await readTaskInput(request)
      if (!input) return problem(400)
      await recordWrite(request)
      Object.assign(task, input)
      return noContent()
    }),
    http.put('/api/jobs/:jobId/tasks/:taskId/complete', async ({ request, params }) => {
      const rejection = rejectWrite(request)
      if (rejection) return rejection
      const task = findJob(params.jobId)?.jobTasks.find(({ id }) => id === params.taskId)
      if (!task) return problem(404)
      if (task.status === JobTaskStatus.Cancelled) return problem(409)
      await recordWrite(request)
      task.status = JobTaskStatus.Completed
      return noContent()
    }),
    http.get('/api/auth/csrf', () => {
      state.tokenRequests += 1
      return HttpResponse.json({ token: validToken() })
    }),
    http.get('/api/auth/me', () => (state.signedIn ? HttpResponse.json(testUser) : problem(401))),
    http.post('/api/auth/login', async ({ request }) => {
      const rejection = rejectWrite(request, { anonymous: true })
      if (rejection) return rejection
      const body = (await request.json()) as { userName: string; password: string }
      if (body.userName !== testUser.userName || body.password !== testPassword) return problem(401)
      state.signedIn = true
      return noContent()
    }),
    http.post('/api/auth/logout', ({ request }) => {
      const rejection = rejectWrite(request)
      if (rejection) return rejection
      state.signedIn = false
      return noContent()
    }),
  )

  return { state, rejectWrite }
}
