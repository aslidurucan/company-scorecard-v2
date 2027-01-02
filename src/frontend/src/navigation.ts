import { useSyncExternalStore } from 'react';

/** The app's paths and client-side navigation (plan 0003, L-3; A-1: its own module, so no import cycle). */
export const LOGIN_PATH = '/giris';
export const HOME_PATH = '/';
export const USERS_PATH = '/ayarlar/kullanicilar';
export const INVITE_PATH = `${USERS_PATH}/davet`;
export const INVITATIONS_PATH = '/ayarlar/davetler';
export const invitationPath = (id: string) => `${INVITATIONS_PATH}/${encodeURIComponent(id)}`;
/** The invited person's page, open without a session; the link's secret follows the #, which no server sees (ADR-0005). */
export const ACCEPT_PATH = '/davet';
export const invitationLink = (token: string) => `${window.location.origin}${ACCEPT_PATH}#${token}`;
/** The same for someone who forgot their password (spec 0011, ADR-0007). */
export const RESET_PASSWORD_PATH = '/parola-yenile';
export const passwordResetLink = (token: string) => `${window.location.origin}${RESET_PASSWORD_PATH}#${token}`;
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

function subscribeToHash(onChange: () => void) {
  window.addEventListener('hashchange', onChange);
  const unsubscribe = subscribeToHistory(onChange);
  return () => {
    window.removeEventListener('hashchange', onChange);
    unsubscribe();
  };
}

/** What follows the # in the address; re-renders when another link is pasted over it. */
export function useHash(): string {
  return useSyncExternalStore(subscribeToHash, () => window.location.hash.slice(1));
}

/** The history entry of a page opened by a button or link that is gone with its page: the new page takes the focus. */
export const FOCUS_LOST = 'focus-lost';

/** True once for a page opened that way; a reload or the back button does not repeat it. */
export function takeFocusLost(): boolean {
  if (window.history.state !== FOCUS_LOST) return false;
  window.history.replaceState(null, '');
  return true;
}

/** The history entry of the user list after an invitation was cancelled: the list says so once. */
export const INVITATION_CANCELLED = 'invitation-cancelled';

/** Gives the focus a place after what held it was disabled or went away; a focus the user has moved elsewhere stays. */
export function focusIfLost(element: HTMLElement | null | undefined): void {
  if (document.activeElement === document.body) element?.focus();
}

/** A new history entry, no full page load. */
export function navigate(path: string, state: typeof FOCUS_LOST | typeof INVITATION_CANCELLED | null = null): void {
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
