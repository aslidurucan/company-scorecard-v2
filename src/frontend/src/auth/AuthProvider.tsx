import { createContext, use, useEffect, useState, type ReactNode } from 'react';
import type { AuthClient, Session } from './authClient';

/** checking: the silent refresh on page open has not answered yet. */
export type AuthStatus = 'checking' | 'signed-in' | 'signed-out';

interface AuthState {
  client: AuthClient;
  status: AuthStatus;
  session: Session | null;
}

const AuthContext = createContext<AuthState | null>(null);

export function AuthProvider({ client, children }: { client: AuthClient; children: ReactNode }) {
  const [state, setState] = useState<{ status: AuthStatus; session: Session | null }>(() =>
    client.current ? { status: 'signed-in', session: client.current } : { status: 'checking', session: null },
  );

  useEffect(() => {
    let active = true;
    const unsubscribe = client.subscribe((session) => {
      if (active) setState({ status: session ? 'signed-in' : 'signed-out', session });
    });
    if (!client.current) {
      // Page open: a refresh cookie may still hold a session (AC-7). Unreachable → the sign-in screen,
      // whose own attempt then reports "ulaşılamıyor".
      client.restore().then(
        (session) => active && setState({ status: session ? 'signed-in' : 'signed-out', session }),
        () => active && setState({ status: 'signed-out', session: null }),
      );
    }
    return () => {
      active = false;
      unsubscribe();
    };
  }, [client]);

  return <AuthContext value={{ client, ...state }}>{children}</AuthContext>;
}

export function useAuth(): AuthState {
  const state = use(AuthContext);
  if (!state) throw new Error('useAuth needs an AuthProvider');
  return state;
}
