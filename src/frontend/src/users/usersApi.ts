import { isBody, isNullOr, oneOf, send, texts } from '../api';
import type { AuthClient } from '../auth/authClient';
import { isMoment, ROLE_CODES, type RoleCode } from '../invitations/invitationsApi';

/** GET /api/users (spec 0003, Req 6): the session's organization, already in role and name order. */
export interface UserSummary {
  id: string;
  name: string;
  email: string;
  role: string;
}

/** A user's access (spec 0009, Req 2); the other states are pending invitations, whose id is the invitation's (spec 0008, Req 2). */
export type UserAccess = 'active' | 'disabled';
export type UserStatus = UserAccess | 'invited' | 'invite-expired';

export interface UserRow extends UserSummary {
  status: UserStatus;
}

export interface UserDetail extends UserSummary {
  organizationName: string;
  status: UserAccess;
  /** Sent back with a change: an older one is refused (spec 0009, Req 5). */
  version: number;
  roleCode: RoleCode;
  /** The session's own user. */
  isSelf: boolean;
  /** The password reset link that still works, if there is one (spec 0011, Req 1); never the link itself. */
  passwordReset: PendingPasswordReset | null;
}

export interface PendingPasswordReset {
  id: string;
  expiresAt: string;
}

/** The link's secret part: the server gives it once. */
export interface PasswordResetReadyData {
  token: string;
  expiresAt: string;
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

const STATUSES: unknown[] = ['active', 'disabled', 'invited', 'invite-expired'] satisfies UserStatus[];
const isRow = (value: unknown): value is UserRow => isSummary(value) && STATUSES.includes((value as unknown as Record<string, unknown>).status);

const isAccess = oneOf<UserAccess>('active', 'disabled');
const isRoleCode = oneOf<RoleCode>(...ROLE_CODES);

const isPending = (value: unknown): value is PendingPasswordReset => isBody(value) && texts(value, 'id') && isMoment(value.expiresAt);
const isPendingOrNull = isNullOr(isPending);
const isReady = (value: unknown): value is PasswordResetReadyData => isBody(value) && texts(value, 'token') && isMoment(value.expiresAt);

function isDetail(value: unknown): value is UserDetail {
  if (!isSummary(value)) return false;
  const body = value as unknown as Record<string, unknown>;
  return (
    isText(body.organizationName) &&
    isAccess(body.status) &&
    typeof body.version === 'number' &&
    isRoleCode(body.roleCode) &&
    typeof body.isSelf === 'boolean' &&
    isPendingOrNull(body.passwordReset)
  );
}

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

const pathOf = (id: string) => `/api/users/${encodeURIComponent(id)}`;

export const fetchUser = (client: AuthClient, id: string) => get(client, pathOf(id), isDetail);

/** The three changes (spec 0009) answer with the user as they are now. */
export const changeRole = (client: AuthClient, { id, version }: UserDetail, role: RoleCode) =>
  send(client, 'POST', `${pathOf(id)}/role`, { role, version }, isDetail);

export const disableUser = (client: AuthClient, { id, version }: UserDetail) => send(client, 'POST', `${pathOf(id)}/disable`, { version }, isDetail);

export const enableUser = (client: AuthClient, { id, version }: UserDetail) => send(client, 'POST', `${pathOf(id)}/enable`, { version }, isDetail);

/** Refused when the user or the pending link is no longer what this page shows (spec 0011, Req 1). */
export const createPasswordResetLink = (client: AuthClient, { id, version, passwordReset }: UserDetail) =>
  send(client, 'POST', `${pathOf(id)}/password-reset`, { version, pendingId: passwordReset?.id ?? null }, isReady);
