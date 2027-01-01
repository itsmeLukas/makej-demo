import { api, clearCsrfToken } from '../../api/client'

export interface CurrentUser {
  id: string
  userName: string
}

export interface Credentials {
  userName: string
  password: string
}

export async function getCurrentUser(signal?: AbortSignal): Promise<CurrentUser> {
  const response = await api.get<CurrentUser>('/auth/me', { signal })
  return response.data
}

export async function login(credentials: Credentials): Promise<void> {
  await api.post('/auth/login', credentials)
  clearCsrfToken()
}

export async function logout(): Promise<void> {
  try {
    await api.post('/auth/logout')
  } finally {
    clearCsrfToken()
  }
}
