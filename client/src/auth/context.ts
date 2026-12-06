import { createContext } from 'react'
import type { LoginInput, RegisterInput, User } from '../api/types'

export interface AuthContextValue {
  user: User | null
  isAdmin: boolean
  login: (input: LoginInput) => Promise<User>
  register: (input: RegisterInput) => Promise<User>
  logout: () => void
}

export const AuthContext = createContext<AuthContextValue | null>(null)
