import { useSyncExternalStore } from 'react';

/** The app's paths and client-side navigation (plan 0003, L-3; A-1: its own module, so no import cycle). */
export const LOGIN_PATH = '/giris';
export const HOME_PATH = '/';
export const USERS_PATH = '/ayarlar/kullanicilar';
export const QUOTES_PATH = '/teklifler';
export const NEW_QUOTE_PATH = '/teklifler/yeni';
export const quotePath = (id: string) => `${QUOTES_PATH}/${encodeURIComponent(id)}`;
export const editQuotePath = (id: string) => `${quotePath(id)}/duzenle`;

function subscribeToHistory(onChange: () => void) {
  window.addEventListener('popstate', onChange);
  return () => window.removeEventListener('popstate', onChange);
}

const currentPath = () => window.location.pathname;

/** The current path; re-renders on navigate() and on the browser's back and forward. */
export function usePath(): string {
  return useSyncExternalStore(subscribeToHistory, currentPath);
}

/** A new history entry, no full page load. */
export function navigate(path: string): void {
  if (window.location.pathname === path) return;
  window.history.pushState(null, '', path);
  window.dispatchEvent(new PopStateEvent('popstate'));
}

/** Replaces the current entry (redirects): the URL changes with the screen, the back button skips it. */
export function redirect(path: string): void {
  if (window.location.pathname === path) return;
  window.history.replaceState(null, '', path);
  window.dispatchEvent(new PopStateEvent('popstate'));
}
