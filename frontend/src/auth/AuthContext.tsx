import { useQueryClient } from '@tanstack/react-query';
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, refreshSession, setSession, setSessionEndedHandler } from '../api/client';
import type { AuthResponse, SignedInUser } from '../api/types';

interface AuthState {
  user: SignedInUser | null;
  /** True until we know whether the refresh cookie still gives us a session. */
  isLoading: boolean;
  /** The user chose to leave, so the next sign-in should not return to their last page. */
  signedOut: boolean;
  signIn: (email: string, password: string) => Promise<SignedInUser>;
  register: (fullName: string, email: string, password: string) => Promise<SignedInUser>;
  signOut: () => Promise<void>;
  /** After the profile is saved, so the sidebar shows the new name without signing in again. */
  rename: (fullName: string) => void;
}

const AuthContext = createContext<AuthState | null>(null);

// Not a secret: only remembers that it is worth asking the server for a session on page load.
const HINT = 'arthavest.signed-in';
const hint = {
  read: () => { try { return localStorage.getItem(HINT) === '1'; } catch { return false; } },
  write: (on: boolean) => { try { if (on) localStorage.setItem(HINT, '1'); else localStorage.removeItem(HINT); } catch { /* private mode */ } },
};

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [user, setUser] = useState<SignedInUser | null>(null);
  const [isLoading, setLoading] = useState(hint.read);
  const [signedOut, setSignedOut] = useState(false);

  const begin = useCallback((auth: AuthResponse) => {
    // Another person may have been signed in on this tab. Their cached data must not be shown.
    queryClient.clear();
    setSession(auth);
    hint.write(true);
    setSignedOut(false);
    setUser(auth.user);
    return auth.user;
  }, [queryClient]);

  const end = useCallback(() => {
    setSession(null);
    hint.write(false);
    setUser(null);
    queryClient.clear();
  }, [queryClient]);

  useEffect(() => setSessionEndedHandler(end), [end]);

  useEffect(() => {
    if (!hint.read()) return;
    let cancelled = false;
    refreshSession()
      .then((auth) => {
        if (cancelled) return;
        if (auth) setUser(auth.user);
        else end();
      })
      .catch(() => { /* server unreachable: show the sign-in page, keep the hint */ })
      .finally(() => { if (!cancelled) setLoading(false); });
    return () => { cancelled = true; };
  }, [end]);

  const rename = useCallback((fullName: string) => setUser((u) => u && { ...u, fullName }), []);

  const value = useMemo<AuthState>(() => ({
    user,
    isLoading,
    signedOut,
    signIn: async (email, password) => begin(await api.post<AuthResponse>('/auth/login', { email, password })),
    register: async (fullName, email, password) =>
      begin(await api.post<AuthResponse>('/auth/register', { fullName, email, password })),
    signOut: async () => {
      try { await api.post('/auth/logout'); } finally { setSignedOut(true); end(); }
    },
    rename,
  }), [user, isLoading, signedOut, begin, end, rename]);

  return <AuthContext value={value}>{children}</AuthContext>;
}

export function useAuth(): AuthState {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider');
  return value;
}

/** Same hook for pages that only exist for signed-in users. */
export function useUser(): SignedInUser {
  const { user } = useAuth();
  if (!user) throw new Error('No signed-in user');
  return user;
}
