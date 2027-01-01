import { screen, waitFor } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { buildJob, buildTask, useFakeBackend } from '../../test/fakeBackend'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'
import { JobTaskStatus } from '../jobTasks/jobTasksApi'

describe('job list', () => {
  it('lists jobs and opens the detail', async () => {
    const job = buildJob({ description: 'Koupelna a kuchyň' })
    useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp('/jobs')

    await user.click(await screen.findByRole('link', { name: /Rekonstrukce Novák/ }))

    expect(await screen.findByRole('heading', { name: job.name, level: 1 })).toBeInTheDocument()
  })

  it('offers creating the first job when there are none', async () => {
    useFakeBackend({ signedIn: true })
    const user = renderApp('/jobs')

    await user.click(await screen.findByRole('link', { name: 'Vytvořit první zakázku' }))

    expect(screen.getByRole('heading', { name: 'Nová zakázka' })).toBeInTheDocument()
  })

  it('shows an error and loads the list again on retry', async () => {
    useFakeBackend({ signedIn: true, jobs: [buildJob()] })
    server.use(http.get('/api/jobs', () => new HttpResponse(null, { status: 500 }), { once: true }))
    const user = renderApp('/jobs')

    await user.click(await screen.findByRole('button', { name: 'Zkusit znovu' }))

    expect(await screen.findByRole('link', { name: /Rekonstrukce Novák/ })).toBeInTheDocument()
  })

  it('leads to login with an explanation when the session has expired', async () => {
    const { state } = useFakeBackend({ signedIn: true, jobs: [buildJob()] })
    const user = renderApp('/jobs/new')
    await user.type(await screen.findByLabelText('Název'), 'Nová')

    state.signedIn = false
    await user.click(screen.getByRole('button', { name: 'Vytvořit zakázku' }))

    expect(await screen.findByText(/Přihlášení vypršelo/)).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Přihlášení' })).toBeInTheDocument()
  })
})

describe('job form', () => {
  it('creates one job even on a double click and shows its detail', async () => {
    const { state } = useFakeBackend({ signedIn: true })
    const user = renderApp('/jobs/new')

    await user.type(await screen.findByLabelText('Název'), '  Koupelna Kuřim  ')
    await user.dblClick(screen.getByRole('button', { name: 'Vytvořit zakázku' }))

    expect(
      await screen.findByRole('heading', { name: 'Koupelna Kuřim', level: 1 }),
    ).toBeInTheDocument()
    expect(state.writes).toEqual([
      { method: 'POST', path: '/api/jobs', body: { name: 'Koupelna Kuřim', description: null } },
    ])
  })

  it.each([
    ['   ', 'Zadej název zakázky.'],
    ['x'.repeat(101), 'Nejvýš 100 znaků.'],
  ])('rejects an invalid name without calling the API', async (name, message) => {
    const { state } = useFakeBackend({ signedIn: true })
    const user = renderApp('/jobs/new')

    await user.click(await screen.findByLabelText('Název'))
    await user.paste(name)
    await user.click(screen.getByRole('button', { name: 'Vytvořit zakázku' }))

    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(screen.getByLabelText('Název')).toBeInvalid()
    expect(state.writes).toEqual([])
  })

  it('keeps the entered data after a server error, and saving then works', async () => {
    const { state } = useFakeBackend({ signedIn: true })
    server.use(
      http.post('/api/jobs', () => new HttpResponse(null, { status: 500 }), { once: true }),
    )
    const user = renderApp('/jobs/new')
    await user.type(await screen.findByLabelText('Název'), 'Střecha')
    await user.click(screen.getByRole('button', { name: 'Vytvořit zakázku' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Na serveru se něco pokazilo')
    expect(screen.getByLabelText('Název')).toHaveValue('Střecha')

    await user.click(screen.getByRole('button', { name: 'Vytvořit zakázku' }))
    await screen.findByRole('heading', { name: 'Střecha', level: 1 })
    expect(state.writes).toHaveLength(1)
  })

  it('edits a job, sends both fields and shows the saved values', async () => {
    const job = buildJob({ description: 'Původní popis' })
    const { state } = useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}/edit`)

    const description = await screen.findByLabelText('Popis (nepovinný)')
    expect(description).toHaveValue('Původní popis')
    await user.clear(description)
    await user.type(screen.getByLabelText('Název'), ' ml.')
    await user.click(screen.getByRole('button', { name: 'Uložit změny' }))

    expect(
      await screen.findByRole('heading', { name: 'Rekonstrukce Novák ml.', level: 1 }),
    ).toBeInTheDocument()
    expect(state.writes[0]?.body).toEqual({ name: 'Rekonstrukce Novák ml.', description: null })
  })
})

describe('job detail', () => {
  it('shows a not found message for an unknown job', async () => {
    useFakeBackend({ signedIn: true })
    renderApp('/jobs/00000000-0000-4000-8000-000000000000')

    expect(await screen.findByRole('heading', { name: 'Zakázka nenalezena' })).toBeInTheDocument()
  })

  it('completes a task and updates the progress', async () => {
    const job = buildJob({
      jobTasks: [
        buildTask({ name: 'Objednat dlažbu', dueDate: '2026-12-28' }),
        buildTask({ name: 'Vybourat příčku', status: JobTaskStatus.Completed }),
        buildTask({ name: 'Obhlídka', status: JobTaskStatus.Cancelled }),
      ],
    })
    useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}`)

    expect(await screen.findByText('Hotovo 1 z 2')).toBeInTheDocument()
    expect(screen.getByText('Do 28. 12. 2026')).toBeInTheDocument()
    expect(screen.getAllByRole('button', { name: /Dokončit úkol/ })).toHaveLength(1)
    await user.click(screen.getByRole('button', { name: 'Dokončit úkol Objednat dlažbu' }))

    expect(await screen.findByText('Hotovo 2 z 2')).toBeInTheDocument()
    expect(screen.queryByRole('button', { name: /Dokončit úkol/ })).not.toBeInTheDocument()
  })

  it('explains a conflict and refreshes the outdated task', async () => {
    const task = buildTask()
    const job = buildJob({ jobTasks: [task] })
    const { state } = useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}`)
    const button = await screen.findByRole('button', { name: /Dokončit úkol/ })

    state.jobs = [{ ...job, jobTasks: [{ ...task, status: JobTaskStatus.Cancelled }] }]
    await user.click(button)

    expect(await screen.findByRole('alert')).toHaveTextContent('Úkol se nepodařilo dokončit')
    await waitFor(() => expect(screen.getByText('Zrušeno')).toBeInTheDocument())
  })
})
