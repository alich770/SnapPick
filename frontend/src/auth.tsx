import { createContext, useContext, useState, type ReactNode } from 'react'
import { Navigate } from 'react-router-dom'
import { authStorage } from './api'
import type { AuthUser, Role } from './types'

interface AuthContextValue {
  user: AuthUser | null
  login: (user: AuthUser) => void
  logout: () => void
}

const AuthContext = createContext<AuthContextValue>({ user: null, login: () => {}, logout: () => {} })

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<AuthUser | null>(() => authStorage.load())

  const login = (u: AuthUser) => {
    authStorage.save(u)
    setUser(u)
  }
  const logout = () => {
    authStorage.clear()
    setUser(null)
  }

  return <AuthContext.Provider value={{ user, login, logout }}>{children}</AuthContext.Provider>
}

export const useAuth = () => useContext(AuthContext)

// Home path for each role after logging in.
export const roleHome = (role: Role) =>
  ({ Client: '/client', Agent: '/agent', Driver: '/driver', SortingCenter: '/sorting', Admin: '/admin', OperationsManager: '/ops' })[role]

// Staff (admins, operations managers) log in at /admin/login, not on the public page.
export const isStaff = (role: Role) => role === 'Admin' || role === 'OperationsManager'

// Wraps a page so only the given role can see it.
export function RequireRole({ role, children }: { role: Role; children: ReactNode }) {
  const { user } = useAuth()
  if (!user) return <Navigate to={isStaff(role) ? '/admin/login' : '/login'} replace />
  if (user.role !== role) return <Navigate to={roleHome(user.role)} replace />
  return <>{children}</>
}
