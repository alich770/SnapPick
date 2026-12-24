// Small fetch wrapper: adds the JWT token and turns API errors into readable messages.

const TOKEN_KEY = 'snappick.auth'

export class ApiError extends Error {
  status: number
  // The full problem response, for errors that carry extra data (like a list of accounts to choose from).
  data: Record<string, unknown> | null
  constructor(status: number, message: string, data: Record<string, unknown> | null = null) {
    super(message)
    this.status = status
    this.data = data
  }
}

function token(): string | null {
  try {
    const raw = localStorage.getItem(TOKEN_KEY)
    return raw ? JSON.parse(raw).token : null
  } catch {
    return null
  }
}

export async function api<T = unknown>(path: string, options: { method?: string; body?: unknown } = {}): Promise<T> {
  const headers: Record<string, string> = { 'Content-Type': 'application/json' }
  const t = token()
  if (t) headers.Authorization = `Bearer ${t}`

  const res = await fetch(`/api${path}`, {
    method: options.method ?? (options.body ? 'POST' : 'GET'),
    headers,
    body: options.body ? JSON.stringify(options.body) : undefined,
  })

  if (res.status === 204) return undefined as T
  const data = await res.json().catch(() => null)

  if (!res.ok) {
    if (res.status === 401 && t) {
      localStorage.removeItem(TOKEN_KEY)
      window.location.href = /^\/(admin|ops)/.test(window.location.pathname) ? '/admin/login' : '/login'
    }
    // ASP.NET validation errors come as { errors: { Field: [msg] } }; problems as { title }.
    const validation = data?.errors ? Object.values(data.errors as Record<string, string[]>).flat()[0] : null
    throw new ApiError(res.status, validation ?? data?.title ?? 'Something went wrong. Try again.', data)
  }
  return data as T
}

// Fetches a file the API protects (PDF documents) and opens or saves it.
export async function openFile(path: string, filename: string, mode: 'open' | 'download' = 'open') {
  const t = token()
  const res = await fetch(`/api${path}`, { headers: t ? { Authorization: `Bearer ${t}` } : {} })
  if (!res.ok) {
    const data = await res.json().catch(() => null)
    throw new ApiError(res.status, data?.title ?? 'The document could not be created.')
  }
  const url = URL.createObjectURL(await res.blob())
  if (mode === 'open' && window.open(url, '_blank')) {
    setTimeout(() => URL.revokeObjectURL(url), 60_000)
    return
  }
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 10_000)
}

export const authStorage = {
  key: TOKEN_KEY,
  load() {
    try {
      const raw = localStorage.getItem(TOKEN_KEY)
      return raw ? JSON.parse(raw) : null
    } catch {
      return null
    }
  },
  save(value: unknown) {
    localStorage.setItem(TOKEN_KEY, JSON.stringify(value))
  },
  clear() {
    localStorage.removeItem(TOKEN_KEY)
  },
}
