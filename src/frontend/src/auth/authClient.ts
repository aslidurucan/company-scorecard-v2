/**
 * Session client (spec 0002, ADR-0003). The access token lives only in memory; the refresh token is an
 * HttpOnly cookie the browser sends to /api/auth/refresh and /api/auth/logout.
 */

export interface Profile {
  name: string;
  role: string;
  organizationName: string;
  /** The role's permission codes (spec 0003): the menu shows only what they allow; the server decides. */
  permissions: string[];
}

export interface Session {
  accessToken: string;
  profile: Profile;
}

/** Serializes refreshes across tabs (navigator.locks), within one tab (single flight), or in tests. */
export interface RefreshLock {
  run<T>(task: () => Promise<T>): Promise<T>;
}

/** What tabs tell each other (BroadcastChannel 'scorecard-auth'). */
export type AuthMessage = { kind: 'refreshed'; version: number; session: Session } | { kind: 'signed-out' };

export interface AuthChannel {
  post(message: AuthMessage): void;
  subscribe(listener: (message: AuthMessage) => void): () => void;
}

export type LoginOutcome =
  | { kind: 'signed-in'; session: Session }
  | { kind: 'invalid' }
  | { kind: 'locked' }
  | { kind: 'rate-limited' }
  | { kind: 'unreachable' };

/** 5xx or no answer: the screen says "ulaşılamıyor" and keeps what the user has. */
export class UnreachableError extends Error {
  constructor() {
    super('server unreachable');
    this.name = 'UnreachableError';
  }
}

/** The session ended (refresh refused): the app returns to the sign-in screen. */
export class SessionEndedError extends Error {
  constructor() {
    super('session ended');
    this.name = 'SessionEndedError';
  }
}

const CSRF = { 'X-Requested-With': 'scorecard' } as const;
const PROBLEMS: Record<string, LoginOutcome['kind']> = {
  'urn:scorecard:auth:invalid-credentials': 'invalid',
  'urn:scorecard:auth:locked': 'locked',
  'urn:scorecard:auth:rate-limited': 'rate-limited',
};

function isSession(value: unknown): value is Session {
  if (typeof value !== 'object' || value === null) return false;
  const body = value as Record<string, unknown>;
  const profile = body.profile as Record<string, unknown> | null | undefined;
  return (
    typeof body.accessToken === 'string' &&
    typeof profile === 'object' &&
    profile !== null &&
    typeof profile.name === 'string' &&
    typeof profile.role === 'string' &&
    typeof profile.organizationName === 'string' &&
    Array.isArray(profile.permissions) &&
    profile.permissions.every((permission) => typeof permission === 'string')
  );
}

async function readSession(response: Response): Promise<Session> {
  const body: unknown = await response.json();
  if (!isSession(body)) throw new UnreachableError();
  return { accessToken: body.accessToken, profile: body.profile };
}

async function send(fetcher: typeof fetch, input: string, init: RequestInit): Promise<Response> {
  let response: Response;
  try {
    response = await fetcher(input, init);
  } catch (error) {
    if (error instanceof DOMException && error.name === 'AbortError') throw error;
    throw new UnreachableError();
  }
  if (response.status >= 500) throw new UnreachableError();
  return response;
}

export interface AuthClientOptions {
  fetch?: typeof fetch;
  lock?: RefreshLock;
  channel?: AuthChannel;
}

export type AuthListener = (session: Session | null) => void;

export class AuthClient {
  private session: Session | null = null;
  private version = 0;
  private readonly listeners = new Set<AuthListener>();
  private readonly fetcher: typeof fetch;
  private readonly lock: RefreshLock;
  private readonly channel: AuthChannel;

  constructor(options: AuthClientOptions = {}) {
    this.fetcher = options.fetch ?? ((input, init) => globalThis.fetch(input, init));
    this.lock = options.lock ?? browserLock();
    this.channel = options.channel ?? browserChannel();
    this.channel.subscribe((message) => this.receive(message));
  }

  get current(): Session | null {
    return this.session;
  }

  subscribe(listener: AuthListener): () => void {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  }

  async login(email: string, password: string): Promise<LoginOutcome> {
    let response: Response;
    try {
      response = await send(this.fetcher, '/api/auth/login', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ email, password }),
        credentials: 'same-origin',
      });
    } catch {
      return { kind: 'unreachable' };
    }

    if (response.ok) {
      try {
        const session = await readSession(response);
        this.version += 1;
        this.set(session);
        return { kind: 'signed-in', session };
      } catch {
        return { kind: 'unreachable' };
      }
    }

    const problem = (await response.json().catch(() => null)) as { type?: unknown } | null;
    const kind = typeof problem?.type === 'string' ? PROBLEMS[problem.type] : undefined;
    return kind ? ({ kind } as LoginOutcome) : { kind: 'unreachable' };
  }

  /**
   * Silent refresh on page open (AC-7, "sayfa yenilense de oturum sürer"). Null when there is no session;
   * throws UnreachableError when the server cannot answer.
   */
  async restore(): Promise<Session | null> {
    try {
      return await this.refresh();
    } catch (error) {
      if (error instanceof SessionEndedError) return null;
      throw error;
    }
  }

  /**
   * Refreshes once across all tabs. A tab that waited for the lock while another tab finished a refresh takes
   * that tab's broadcast instead of spending the (already rotated) cookie again (ADR-0003, Sekmeler). So does a
   * call whose rejected token (`stale`) another call of this tab has already replaced.
   */
  async refresh(stale?: string): Promise<Session> {
    const seen = this.version;
    return this.lock.run(async () => {
      const current = this.session;
      if (current && (this.version !== seen || (stale !== undefined && current.accessToken !== stale))) return current;

      const response = await send(this.fetcher, '/api/auth/refresh', {
        method: 'POST',
        headers: { ...CSRF, Accept: 'application/json' },
        credentials: 'same-origin',
      });
      if (!response.ok) {
        this.set(null);
        throw new SessionEndedError();
      }

      const session = await readSession(response);
      this.version += 1;
      this.set(session);
      this.channel.post({ kind: 'refreshed', version: this.version, session });
      return session;
    });
  }

  /** Logout (AC-8). Throws UnreachableError on 503: the user stays signed in and is told so. */
  async logout(): Promise<void> {
    const response = await send(this.fetcher, '/api/auth/logout', {
      method: 'POST',
      headers: { ...CSRF },
      credentials: 'same-origin',
    });
    if (!response.ok && response.status !== 401) throw new UnreachableError();
    this.set(null);
    this.channel.post({ kind: 'signed-out' });
  }

  /**
   * An API call with the access token. A 401 refreshes and retries once (AC-7); a refused refresh ends the
   * session (SessionEndedError); 5xx and network errors are UnreachableError.
   */
  async fetch(input: string, init: RequestInit = {}): Promise<Response> {
    const session = this.session ?? (await this.refresh());
    const first = await send(this.fetcher, input, withToken(init, session.accessToken));
    if (first.status !== 401) return first;

    const renewed = await this.refresh(session.accessToken);
    const second = await send(this.fetcher, input, withToken(init, renewed.accessToken));
    if (second.status === 401) {
      this.set(null);
      throw new SessionEndedError();
    }
    return second;
  }

  private receive(message: AuthMessage): void {
    if (message.kind === 'signed-out') {
      this.set(null);
      return;
    }
    this.version = Math.max(this.version, message.version) + 1;
    this.set(message.session);
  }

  private set(session: Session | null): void {
    this.session = session;
    for (const listener of this.listeners) listener(session);
  }
}

function withToken(init: RequestInit, token: string): RequestInit {
  const headers = new Headers(init.headers);
  headers.set('Authorization', `Bearer ${token}`);
  return { ...init, headers };
}

/** In-tab single flight: concurrent callers share one run. */
export function singleFlightLock(): RefreshLock {
  let pending: Promise<unknown> | null = null;
  return {
    run<T>(task: () => Promise<T>): Promise<T> {
      const next = (pending ?? Promise.resolve()).catch(() => undefined).then(task);
      pending = next;
      void next.finally(() => {
        if (pending === next) pending = null;
      }).catch(() => undefined);
      return next;
    },
  };
}

function browserLock(): RefreshLock {
  const locks = typeof navigator === 'undefined' ? undefined : navigator.locks;
  if (!locks) return singleFlightLock();
  return { run: <T>(task: () => Promise<T>) => locks.request('scorecard-refresh', task) as Promise<T> };
}

function browserChannel(): AuthChannel {
  if (typeof BroadcastChannel === 'undefined') return { post: () => undefined, subscribe: () => () => undefined };
  const channel = new BroadcastChannel('scorecard-auth');
  return {
    post: (message) => channel.postMessage(message),
    subscribe: (listener) => {
      const handler = (event: MessageEvent<AuthMessage>) => listener(event.data);
      channel.addEventListener('message', handler);
      return () => channel.removeEventListener('message', handler);
    },
  };
}
