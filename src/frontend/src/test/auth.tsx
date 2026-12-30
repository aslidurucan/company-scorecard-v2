import { render } from '@testing-library/react';
import type { ReactNode } from 'react';
import { vi, type Mock } from 'vitest';
import { AuthClient, type AuthChannel, type AuthMessage, type Profile, type RefreshLock } from '../auth/authClient';
import { AuthProvider } from '../auth/AuthProvider';

/** The four roles' permissions (spec 0003, Req 3; quotes.write: spec 0005; users.write: spec 0010; server: RolePermissions.Codes). */
export const ROLE_PERMISSIONS = {
  Sahip: ['expenses.read', 'jobs.read', 'quotes.read', 'quotes.write', 'scorecard.read', 'targets.write', 'users.read', 'users.write'],
  Satış: ['jobs.read', 'quotes.read', 'quotes.write', 'scorecard.read'],
  Finans: ['expenses.read', 'jobs.read', 'quotes.read', 'scorecard.read'],
  Görüntüleyici: ['scorecard.read'],
} as const;

export type RoleName = keyof typeof ROLE_PERMISSIONS;

export const profileOf = (role: RoleName, name = 'Selim Boreas'): Profile => ({
  name,
  role,
  organizationName: 'Boreas Mühendislik',
  permissions: [...ROLE_PERMISSIONS[role]],
});

export const boreasOwner: Profile = profileOf('Sahip');

export const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' },
  });

export const signedIn = (accessToken = 'access-1', profile: Profile = boreasOwner) =>
  json(200, { accessToken, expiresAt: '2026-12-20T09:15:00Z', profile });

export const problem = (status: number, type: string) => json(status, { type, title: type, status });

export const unauthorized = () => problem(401, 'urn:scorecard:auth:unauthorized');

/** A promise the test resolves itself: a request that is still on its way. */
export function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => {
    resolve = r;
  });
  return { promise, resolve };
}

export type Route = (init: RequestInit | undefined) => Response | Promise<Response>;

/**
 * A fetch for the auth endpoints and the routes given; any other URL goes to the global fetch (which the
 * component tests stub as before).
 */
export function authFetch(routes: Record<string, Route>): Mock<typeof fetch> {
  return vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.pathname : input.url;
    const route = routes[url];
    return route ? Promise.resolve(route(init)) : globalThis.fetch(input, init);
  });
}

/** Really queues: a task starts only when the one before it has finished (stands in for navigator.locks). */
export function memoryLock(): RefreshLock {
  let tail: Promise<unknown> = Promise.resolve();
  return {
    run<T>(task: () => Promise<T>): Promise<T> {
      const next = tail.catch(() => undefined).then(task);
      tail = next;
      return next;
    },
  };
}

/** Two tabs: what one posts the other receives, synchronously (BroadcastChannel never echoes to the sender). */
export function channelPair(): [AuthChannel, AuthChannel] {
  const listeners: [Set<(m: AuthMessage) => void>, Set<(m: AuthMessage) => void>] = [new Set(), new Set()];
  const end = (mine: 0 | 1): AuthChannel => ({
    post: (message) => listeners[mine === 0 ? 1 : 0].forEach((listener) => listener(structuredClone(message))),
    subscribe: (listener) => {
      listeners[mine].add(listener);
      return () => listeners[mine].delete(listener);
    },
  });
  return [end(0), end(1)];
}

export const silentChannel = (): AuthChannel => ({ post: () => undefined, subscribe: () => () => undefined });

export function headerOf(init: RequestInit | undefined, name: string): string | null {
  return new Headers(init?.headers).get(name);
}

export interface AuthSetup {
  routes?: Record<string, Route>;
}

/** A client whose page-open refresh signs in Selim Boreas (Sahip, Boreas Mühendislik) unless routes say otherwise. */
export function createTestClient({ routes = {} }: AuthSetup = {}) {
  const fetchMock = authFetch({
    '/api/auth/refresh': () => signedIn(),
    '/api/auth/logout': () => new Response(null, { status: 204 }),
    ...routes,
  });
  const client = new AuthClient({ fetch: fetchMock, lock: memoryLock(), channel: silentChannel() });
  return { client, fetchMock };
}

export function renderWithAuth(ui: ReactNode, setup: AuthSetup = {}) {
  const { client, fetchMock } = createTestClient(setup);
  const view = render(<AuthProvider client={client}>{ui}</AuthProvider>);
  return { ...view, client, fetchMock };
}

export const callsTo = (fetchMock: Mock<typeof fetch>, url: string) =>
  fetchMock.mock.calls.filter(([input]) => input === url);
