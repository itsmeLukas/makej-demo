import { screen } from '@testing-library/react'
import type { UserEvent } from '@testing-library/user-event'
import { http, HttpResponse } from 'msw'
import { testPassword, testUser, useFakeBackend } from '../../test/fakeBackend'
import { renderApp } from '../../test/renderApp'
import { server } from '../../test/server'

async function signIn(user: UserEvent, password = testPassword) {
  await user.type(await screen.findByLabelText('Uživatelské jméno'), testUser.userName)
  await user.type(screen.getByLabelText('Heslo'), password)
  await user.click(screen.getByRole('button', { name: 'Přihlásit se' }))
}

async function openUserMenu(user: UserEvent) {
  await user.click(await screen.findByRole('button', { name: `Účet ${testUser.userName}` }))
}

describe('signing in', () => {
  it('returns to the page the user originally opened', async () => {
    useFakeBackend()
    const user = renderApp('/neexistuje')

    await signIn(user)

    expect(await screen.findByRole('heading', { name: 'Stránka nenalezena' })).toBeInTheDocument()
  })

  it('skips the login page when the session is still valid', async () => {
    useFakeBackend({ signedIn: true })
    renderApp('/login')

    expect(await screen.findByRole('heading', { name: 'Zakázky' })).toBeInTheDocument()
  })

  it('explains a rejected login, mentions the lockout and clears the password', async () => {
    useFakeBackend()
    const user = renderApp('/login')

    await signIn(user, 'wrong-password')

    expect(await screen.findByRole('alert')).toHaveTextContent('na 5 minut zamkne')
    expect(screen.getByLabelText('Heslo')).toHaveValue('')
    expect(screen.getByLabelText('Uživatelské jméno')).toHaveValue(testUser.userName)
  })

  it('asks the user to wait after too many attempts', async () => {
    useFakeBackend()
    server.use(http.post('/api/auth/login', () => new HttpResponse(null, { status: 429 })))
    const user = renderApp('/login')

    await signIn(user)

    expect(await screen.findByRole('alert')).toHaveTextContent('Počkej minutu')
  })

  it('shows and hides the typed password without submitting the form', async () => {
    const { state } = useFakeBackend()
    const user = renderApp('/login')
    const password = await screen.findByLabelText('Heslo')
    await user.type(password, testPassword)

    await user.click(screen.getByRole('button', { name: 'Zobrazit heslo' }))
    expect(password).toHaveAttribute('type', 'text')
    expect(password).toHaveValue(testPassword)
    expect(password).toHaveFocus()

    await user.click(screen.getByRole('button', { name: 'Skrýt heslo' }))
    expect(password).toHaveAttribute('type', 'password')
    expect(state.tokenRequests).toBe(0)
  })

  it('does not call the API with empty fields', async () => {
    const { state } = useFakeBackend()
    const user = renderApp('/login')

    await user.click(await screen.findByRole('button', { name: 'Přihlásit se' }))

    expect(await screen.findByText('Zadej heslo.')).toBeInTheDocument()
    expect(state.tokenRequests).toBe(0)
  })
})

describe('session', () => {
  it('allows login, logout and another login, each with a token for the current identity', async () => {
    const { state } = useFakeBackend()
    const user = renderApp()

    await signIn(user)
    await openUserMenu(user)
    await user.click(screen.getByRole('button', { name: 'Odhlásit se' }))
    await signIn(user)

    expect(await screen.findByRole('heading', { name: 'Zakázky' })).toBeInTheDocument()
    expect(state.tokenRequests).toBe(3)
  })

  it('returns to login when the session has expired, and login then works', async () => {
    const { state } = useFakeBackend()
    const user = renderApp()
    await signIn(user)
    await openUserMenu(user)

    state.signedIn = false
    await user.click(screen.getByRole('button', { name: 'Odhlásit se' }))
    await signIn(user)

    expect(await screen.findByRole('heading', { name: 'Zakázky' })).toBeInTheDocument()
  })

  it('keeps the user signed in and reports the problem when logout fails', async () => {
    useFakeBackend({ signedIn: true })
    server.use(http.post('/api/auth/logout', () => new HttpResponse(null, { status: 500 })))
    const user = renderApp()

    await openUserMenu(user)
    await user.click(screen.getByRole('button', { name: 'Odhlásit se' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Odhlášení se nepovedlo')
    expect(screen.getByRole('button', { name: 'Odhlásit se' })).toBeEnabled()
  })

  it('closes the user menu with Escape and by a click elsewhere', async () => {
    useFakeBackend({ signedIn: true })
    const user = renderApp()

    await openUserMenu(user)
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('button', { name: 'Odhlásit se' })).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: `Účet ${testUser.userName}` })).toHaveFocus()

    await openUserMenu(user)
    await user.click(screen.getByRole('heading', { name: 'Zakázky' }))
    expect(screen.queryByRole('button', { name: 'Odhlásit se' })).not.toBeInTheDocument()
  })

  it('offers a retry when the first session check cannot reach the server', async () => {
    useFakeBackend({ signedIn: true })
    server.use(http.get('/api/auth/me', () => HttpResponse.error(), { once: true }))
    const user = renderApp()

    await user.click(await screen.findByRole('button', { name: 'Zkusit znovu' }))

    expect(await screen.findByRole('heading', { name: 'Zakázky' })).toBeInTheDocument()
  })
})
