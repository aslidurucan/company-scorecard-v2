import { useSyncExternalStore } from 'react';

/** Phone layout breakpoint (spec 0001, AC-7). */
export const PHONE_QUERY = '(max-width: 480px)';

function subscribe(onChange: () => void): () => void {
  const query = window.matchMedia(PHONE_QUERY);
  query.addEventListener('change', onChange);
  return () => query.removeEventListener('change', onChange);
}

export function useIsPhone(): boolean {
  return useSyncExternalStore(subscribe, () => window.matchMedia(PHONE_QUERY).matches, () => false);
}
