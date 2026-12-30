import type { AuthClient } from '../auth/authClient';

/** GET /api/users (spec 0003, Req 6): the session's organization, already in role and name order. */
export interface UserSummary {
  id: string;
  name: string;
  email: string;
  role: string;
}

/** active: a user; the others are pending invitations, whose id is the invitation's (spec 0008, Req 2). */
export type UserStatus = 'active' | 'invited' | 'invite-expired';

export interface UserRow extends UserSummary {
  status: UserStatus;
}

export interface UserDetail extends UserSummary {
  organizationName: string;
}

export type Answer<T> = { kind: 'ok'; data: T } | { kind: 'forbidden' } | { kind: 'not-found' };

/** After this long without an answer the screen shows the error state (as Karne). */
export const USERS_TIMEOUT_MS = 10_000;

const isText = (value: unknown): value is string => typeof value === 'string';

function isSummary(value: unknown): value is UserSummary {
  if (typeof value !== 'object' || value === null) return false;
  const row = value as Record<string, unknown>;
  return isText(row.id) && isText(row.name) && isText(row.email) && isText(row.role);
}

const STATUSES: unknown[] = ['active', 'invited', 'invite-expired'] satisfies UserStatus[];
const isRow = (value: unknown): value is UserRow => isSummary(value) && STATUSES.includes((value as unknown as Record<string, unknown>).status);

const isDetail = (value: unknown): value is UserDetail =>
  isSummary(value) && isText((value as unknown as Record<string, unknown>).organizationName);

/** 403 and 404 are answers, not errors; anything else unexpected throws (the error state). */
async function get<T>(client: AuthClient, path: string, valid: (body: unknown) => body is T): Promise<Answer<T>> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), USERS_TIMEOUT_MS);
  try {
    const response = await client.fetch(path, { headers: { Accept: 'application/json' }, signal: controller.signal });
    if (response.status === 403) return { kind: 'forbidden' };
    if (response.status === 404) return { kind: 'not-found' };
    if (!response.ok) throw new Error(`${path} failed: ${response.status}`);
    const body: unknown = await response.json();
    if (!valid(body)) throw new Error(`${path} has an unexpected shape`);
    return { kind: 'ok', data: body };
  } finally {
    clearTimeout(timer);
  }
}

export const fetchUsers = (client: AuthClient) =>
  get(client, '/api/users', (body): body is UserRow[] => Array.isArray(body) && body.every(isRow));

export const fetchUser = (client: AuthClient, id: string) =>
  get(client, `/api/users/${encodeURIComponent(id)}`, isDetail);
