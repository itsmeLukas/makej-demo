import { fireEvent, screen } from '@testing-library/react'
import { http, HttpResponse } from 'msw'
import { buildCrewMember, buildJob, buildTask, useFakeBackend } from '../../test/fakeBackend'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'

describe('task form', () => {
  it('adds a task from the job detail, once even on a double click', async () => {
    const job = buildJob()
    const { state } = useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}`)

    await user.click(await screen.findByRole('link', { name: 'Přidat úkol' }))
    await user.type(await screen.findByLabelText('Název'), ' Objednat dlažbu ')
    fireEvent.change(screen.getByLabelText('Termín (nepovinný)'), {
      target: { value: '2026-12-28' },
    })
    await user.dblClick(screen.getByRole('button', { name: 'Přidat úkol' }))

    expect(await screen.findByText('Do 28. 12. 2026')).toBeInTheDocument()
    expect(state.writes).toEqual([
      {
        method: 'POST',
        path: `/api/jobs/${job.id}/tasks`,
        body: { name: 'Objednat dlažbu', dueDate: '2026-12-28', assigneeId: null },
      },
    ])
  })

  it('sends null for an empty due date', async () => {
    const job = buildJob()
    const { state } = useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}/tasks/new`)

    await user.type(await screen.findByLabelText('Název'), 'Úklid')
    await user.click(screen.getByRole('button', { name: 'Přidat úkol' }))

    await screen.findByRole('link', { name: 'Úklid' })
    expect(state.writes[0]?.body).toEqual({ name: 'Úklid', dueDate: null, assigneeId: null })
  })

  it('keeps the unchanged due date when only the name is edited', async () => {
    const task = buildTask({ dueDate: '2026-12-28' })
    const job = buildJob({ jobTasks: [task] })
    const { state } = useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}`)

    await user.click(await screen.findByRole('link', { name: task.name }))
    await user.type(await screen.findByLabelText('Název'), ' 20 m²')
    await user.click(screen.getByRole('button', { name: 'Uložit změny' }))

    await screen.findByRole('link', { name: 'Objednat dlažbu 20 m²' })
    expect(state.writes).toEqual([
      {
        method: 'PUT',
        path: `/api/jobs/${job.id}/tasks/${task.id}`,
        body: { name: 'Objednat dlažbu 20 m²', dueDate: '2026-12-28', assigneeId: null },
      },
    ])
  })

  it('rejects a half-filled date instead of removing it', async () => {
    const task = buildTask({ dueDate: '2026-12-28' })
    const job = buildJob({ jobTasks: [task] })
    const { state } = useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}/tasks/${task.id}/edit`)

    // What a browser reports after the user deletes only the day; jsdom cannot simulate it.
    const dueDate = await screen.findByLabelText('Termín (nepovinný)')
    fireEvent.change(dueDate, { target: { value: '' } })
    Object.defineProperty(dueDate, 'validity', { value: { badInput: true } })
    await user.click(screen.getByRole('button', { name: 'Uložit změny' }))

    expect(await screen.findByText('Doplň celé platné datum.')).toBeInTheDocument()
    expect(state.writes).toEqual([])
  })

  it.each([
    [' ', 'Zadej název úkolu.'],
    ['x'.repeat(201), 'Nejvýš 200 znaků.'],
  ])('rejects an invalid name without calling the API', async (name, message) => {
    const job = buildJob()
    const { state } = useFakeBackend({ signedIn: true, jobs: [job] })
    const user = renderApp(`/jobs/${job.id}/tasks/new`)

    await user.click(await screen.findByLabelText('Název'))
    await user.paste(name)
    await user.click(screen.getByRole('button', { name: 'Přidat úkol' }))

    expect(await screen.findByText(message)).toBeInTheDocument()
    expect(state.writes).toEqual([])
  })

  it('keeps the entered data after a validation error from the server', async () => {
    const job = buildJob()
    useFakeBackend({ signedIn: true, jobs: [job] })
    server.use(
      http.post('/api/jobs/:jobId/tasks', () =>
        HttpResponse.json({ errors: { Name: ['Invalid.'] } }, { status: 400 }),
      ),
    )
    const user = renderApp(`/jobs/${job.id}/tasks/new`)

    await user.type(await screen.findByLabelText('Název'), 'Úklid')
    await user.click(screen.getByRole('button', { name: 'Přidat úkol' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Zkontroluj formulář')
    expect(screen.getByLabelText('Název')).toHaveValue('Úklid')
  })

  it('reports a task that is not part of the job', async () => {
    const job = buildJob()
    useFakeBackend({ signedIn: true, jobs: [job, buildJob({ jobTasks: [buildTask()] })] })
    renderApp(`/jobs/${job.id}/tasks/${crypto.randomUUID()}/edit`)

    expect(await screen.findByRole('heading', { name: 'Úkol nenalezen' })).toBeInTheDocument()
  })

  describe('assignee', () => {
    const petr = buildCrewMember({ name: 'Petr Svoboda' })
    const jan = buildCrewMember({ name: 'Jan Dvořák', nickname: 'Honza' })
    const crewMembers = [jan, petr]
    const assigneeField = () => screen.findByLabelText('Pracovník (nepovinný)')

    it('assigns a new task and shows the member in the job detail', async () => {
      const job = buildJob()
      const { state } = useFakeBackend({ signedIn: true, jobs: [job], crewMembers })
      const user = renderApp(`/jobs/${job.id}/tasks/new`)

      await user.type(await screen.findByLabelText('Název'), 'Úklid')
      await user.selectOptions(await assigneeField(), 'Jan Dvořák (Honza)')
      await user.click(screen.getByRole('button', { name: 'Přidat úkol' }))

      // Wait for the detail first; the form offers the same name as an option.
      await screen.findByRole('heading', { name: job.name })
      expect(await screen.findByText('Jan Dvořák (Honza)')).toBeInTheDocument()
      expect(state.writes[0]?.body).toEqual({ name: 'Úklid', dueDate: null, assigneeId: jan.id })
    })

    it.each([
      ['keeps the unchanged assignee', null, petr.id],
      ['changes the assignee', 'Jan Dvořák (Honza)', jan.id],
      ['removes the assignee', 'Nepřiřazeno', null],
    ])('%s when a task is edited', async (_, option, expected) => {
      const task = buildTask({ assigneeId: petr.id })
      const job = buildJob({ jobTasks: [task] })
      const { state } = useFakeBackend({ signedIn: true, jobs: [job], crewMembers })
      const user = renderApp(`/jobs/${job.id}/tasks/${task.id}/edit`)

      expect(await assigneeField()).toHaveDisplayValue('Petr Svoboda')
      if (option) await user.selectOptions(await assigneeField(), option)
      await user.click(screen.getByRole('button', { name: 'Uložit změny' }))

      await screen.findByRole('heading', { name: job.name })
      expect(state.writes.map(({ body }) => body)).toEqual([
        { name: task.name, dueDate: null, assigneeId: expected },
      ])
    })

    it.each([
      ['new', 'Nepřiřazeno'],
      ['edit', 'Petr Svoboda'],
    ])('does not offer the %s form until the crew is loaded', async (page, selected) => {
      const task = buildTask({ assigneeId: petr.id })
      const job = buildJob({ jobTasks: [task] })
      useFakeBackend({ signedIn: true, jobs: [job], crewMembers })
      server.use(
        http.get('/api/crew-members', () => new HttpResponse(null, { status: 500 }), { once: true }),
      )
      const user = renderApp(`/jobs/${job.id}/tasks/${page === 'new' ? 'new' : `${task.id}/edit`}`)

      const retry = await screen.findByRole('button', { name: 'Zkusit znovu' })
      expect(screen.queryByLabelText('Název')).not.toBeInTheDocument()
      await user.click(retry)

      expect(await assigneeField()).toHaveDisplayValue(selected)
    })

    it('keeps the job detail usable when the crew cannot be loaded', async () => {
      const task = buildTask({ assigneeId: petr.id })
      const job = buildJob({ jobTasks: [task, buildTask({ name: 'Úklid' })] })
      useFakeBackend({ signedIn: true, jobs: [job], crewMembers })
      server.use(http.get('/api/crew-members', () => new HttpResponse(null, { status: 500 })))
      renderApp(`/jobs/${job.id}`)

      expect(await screen.findAllByText('Jméno pracovníka se nepodařilo načíst')).toHaveLength(1)
      expect(screen.getByRole('button', { name: `Dokončit úkol ${task.name}` })).toBeEnabled()
    })
  })
})
