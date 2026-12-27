import { useSyncExternalStore } from 'react';

/** The app's paths and client-side navigation (plan 0003, L-3; A-1: its own module, so no import cycle). */
export const LOGIN_PATH = '/giris';
export const HOME_PATH = '/';
export const USERS_PATH = '/ayarlar/kullanicilar';
export const QUOTES_PATH = '/teklifler';
export const NEW_QUOTE_PATH = '/teklifler/yeni';
export const quotePath = (id: string) => `${QUOTES_PATH}/${encodeURIComponent(id)}`;
export const editQuotePath = (id: string) => `${quotePath(id)}/duzenle`;
export const winQuotePath = (id: string) => `${quotePath(id)}/kazan`;
export const JOBS_PATH = '/isler';
export const jobPath = (id: string) => `${JOBS_PATH}/${encodeURIComponent(id)}`;

function subscribeToHistory(onChange: () => void) {
  window.addEventListener('popstate', onChange);
  return () => window.removeEventListener('popstate', onChange);
}

const currentPath = () => window.location.pathname;

/** The current path; re-renders on navigate() and on the browser's back and forward. */
export function usePath(): string {
  return useSyncExternalStore(subscribeToHistory, currentPath);
}

/** The history entry of a page opened by saving a form: the button that had the focus is gone. */
export const AFTER_SAVE = 'after-save';

/** True once for a page opened by a save; a reload or the back button does not repeat it. */
export function takeAfterSave(): boolean {
  if (window.history.state !== AFTER_SAVE) return false;
  window.history.replaceState(null, '');
  return true;
}

/** A new history entry, no full page load. */
export function navigate(path: string, state: typeof AFTER_SAVE | null = null): void {
  if (window.location.pathname === path) return;
  window.history.pushState(state, '', path);
  window.dispatchEvent(new PopStateEvent('popstate'));
}

/** Replaces the current entry (redirects): the URL changes with the screen, the back button skips it. */
export function redirect(path: string): void {
  if (window.location.pathname === path) return;
  window.history.replaceState(null, '', path);
  window.dispatchEvent(new PopStateEvent('popstate'));
}
