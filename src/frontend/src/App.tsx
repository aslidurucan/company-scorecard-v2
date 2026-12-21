import { useLayoutEffect, useSyncExternalStore } from 'react';
import { useAuth } from './auth/AuthProvider';
import { LoginPage } from './auth/LoginPage';
import { ScorecardPage } from './scorecard/ScorecardPage';

export const LOGIN_PATH = '/giris';
export const HOME_PATH = '/';

function subscribeToHistory(onChange: () => void) {
  window.addEventListener('popstate', onChange);
  return () => window.removeEventListener('popstate', onChange);
}

const currentPath = () => window.location.pathname;

/**
 * Routing (spec 0002, Req 8): no session → /giris; a session → Karne, also when /giris is opened; after sign-in
 * Karne always opens. The history API is enough for two screens.
 */
export function App() {
  const { status } = useAuth();
  const path = useSyncExternalStore(subscribeToHistory, currentPath);
  const target = status === 'signed-in' ? HOME_PATH : status === 'signed-out' ? LOGIN_PATH : null;

  // Layout effect: the URL changes in the same commit as the screen, never a frame later.
  useLayoutEffect(() => {
    if (target && window.location.pathname !== target) {
      window.history.replaceState(null, '', target);
      window.dispatchEvent(new PopStateEvent('popstate'));
    }
  }, [target, path]);

  if (status === 'checking') return null;
  return status === 'signed-in' ? <ScorecardPage /> : <LoginPage />;
}
