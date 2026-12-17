import { createContext, useContext } from 'react';
import type { AccountProfile } from '../api/client';

export type AuthContextValue = {
  profile: AccountProfile | null;
  loading: boolean;
  cartMergeNotice: string | null;
  register: (input: { name: string; email: string; password: string }) => Promise<void>;
  login: (input: { email: string; password: string }) => Promise<void>;
  logout: () => Promise<void>;
  updateProfile: (input: { currentPassword: string; name: string; newPassword?: string }) => Promise<void>;
};

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth() {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider.');
  return value;
}
