import type { ApiErrorBody } from '~/types'
import { clientConfig, useAuth } from './useAuth'

export class ApiError extends Error {
  constructor(public status: number, public body: ApiErrorBody) {
    super(body.message ?? body.error)
  }
}

/** Calls the C# API with the user's bearer token. */
export function useApi() {
  const { getToken } = useAuth()
  const denied = useState<boolean>('auth.denied', () => false)

  async function request<T>(method: string, path: string, body?: unknown): Promise<T> {
    const token = await getToken()
    const res = await fetch(`${clientConfig().apiBaseUrl}${path}`, {
      method,
      headers: {
        Authorization: `Bearer ${token}`,
        ...(body === undefined ? {} : { 'Content-Type': 'application/json' }),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    })
    if (res.status === 204) return undefined as T
    const text = await res.text()
    const data = text ? JSON.parse(text) : undefined
    if (!res.ok) {
      if (res.status === 403 && data?.error === 'not_household') denied.value = true
      throw new ApiError(res.status, data ?? { error: `http_${res.status}` })
    }
    return data as T
  }

  return {
    denied,
    get: <T>(path: string) => request<T>('GET', path),
    post: <T>(path: string, body?: unknown) => request<T>('POST', path, body ?? {}),
    put: <T>(path: string, body: unknown) => request<T>('PUT', path, body),
    del: <T>(path: string) => request<T>('DELETE', path),
  }
}
