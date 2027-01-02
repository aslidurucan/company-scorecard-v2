import { API_TIMEOUT_MS, get, isBody, isText, oneOf, send, texts, type SaveAnswer } from '../api';
import type { AuthClient } from '../auth/authClient';

export const ROLE_CODES = ['satis', 'finans', 'goruntuleyici', 'sahip'] as const;
export type RoleCode = (typeof ROLE_CODES)[number];

/** The link's secret part: the server gives it once, when the invitation is made or renewed. */
export interface InvitationReadyData {
  id: string;
  token: string;
  expiresAt: string;
}

export interface InvitationDetail {
  id: string;
  name: string;
  email: string;
  role: string;
  organizationName: string;
  status: 'invited' | 'invite-expired';
  expiresAt: string;
}

export interface InvitationPreview {
  organizationName: string;
  name: string;
  email: string;
  role: string;
}

export const isMoment = (value: unknown) => isText(value) && !Number.isNaN(Date.parse(value));
const isReady = (body: unknown): body is InvitationReadyData => isBody(body) && texts(body, 'id', 'token') && isMoment(body.expiresAt);
const isDetail = (body: unknown): body is InvitationDetail =>
  isBody(body) &&
  texts(body, 'id', 'name', 'email', 'role', 'organizationName') &&
  oneOf('invited', 'invite-expired')(body.status) &&
  isMoment(body.expiresAt);
const isPreview = (body: unknown): body is InvitationPreview => isBody(body) && texts(body, 'organizationName', 'name', 'email', 'role');

const moment = new Intl.DateTimeFormat('tr-TR', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  timeZone: 'Europe/Istanbul',
});
/** "10.12.2026 14:30", in the organization's time zone. */
export const formatMoment = (value: string) => moment.format(new Date(value));

const pathOf = (id: string) => `/api/invitations/${encodeURIComponent(id)}`;

export const createInvitation = (client: AuthClient, fields: { name: string; email: string; role: RoleCode }) =>
  send(client, 'POST', '/api/invitations', fields, isReady);

export const fetchInvitation = (client: AuthClient, id: string) => get(client, pathOf(id), isDetail);

export const renewInvitation = (client: AuthClient, id: string) => send(client, 'POST', `${pathOf(id)}/renew`, {}, isReady);

/** Its success has no body (204), so it is read here and not by send(). */
export async function cancelInvitation(client: AuthClient, id: string): Promise<SaveAnswer<null>> {
  const response = await withTimeout((signal) => client.fetch(`${pathOf(id)}/cancel`, { method: 'POST', signal }));
  if (response.status === 403) return { kind: 'forbidden' };
  if (response.status === 404) return { kind: 'not-found' };
  if (response.status === 409) return { kind: 'conflict', reason: 'stale' };
  if (!response.ok) throw new Error(`cancel failed: ${response.status}`);
  return { kind: 'ok', data: null };
}

type LinkRefusal = { kind: 'invalid' } | { kind: 'unusable' } | { kind: 'rate-limited' };

/** The problem types a link's requests may come back with. */
type Refusals<R> = Record<string, R>;

const REFUSALS: Refusals<LinkRefusal> = {
  'urn:scorecard:invitations:invalid': { kind: 'invalid' },
  'urn:scorecard:invitations:unusable': { kind: 'unusable' },
  'urn:scorecard:invitations:rate-limited': { kind: 'rate-limited' },
};

/** The person with the link has no session: a plain request, without a token or a cookie (plan 0008, L-5). */
async function post(path: string, body: object): Promise<{ status: number; body: unknown }> {
  return withTimeout(async (signal) => {
    const response = await fetch(path, {
      method: 'POST',
      headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
      credentials: 'omit',
      signal,
    });
    return { status: response.status, body: response.status === 204 ? null : ((await response.json()) as unknown) };
  });
}

/** Only an answer the server really gives counts as a refusal; a proxy's 404 or 429 page is a connection problem. */
function refusalOf<R>(refusals: Refusals<R>, path: string, answer: { status: number; body: unknown }): R {
  const type = isBody(answer.body) && isText(answer.body.type) ? answer.body.type : '';
  const refusal = refusals[type];
  if (!refusal) throw new Error(`${path} failed: ${answer.status}`);
  return refusal;
}

/** Looks at a link, an invitation's or a password reset's (specs 0008 and 0011). */
export async function previewLink<P, R>(
  path: string,
  token: string,
  valid: (body: unknown) => body is P,
  refusals: Refusals<R>,
): Promise<{ kind: 'ok'; data: P } | R> {
  const answer = await post(path, { token });
  if (answer.status !== 200) return refusalOf(refusals, path, answer);
  if (!valid(answer.body)) throw new Error(`${path} has an unexpected shape`);
  return { kind: 'ok', data: answer.body };
}

/** Uses a link up with the person's new password. */
export async function sendPassword<R>(
  path: string,
  token: string,
  password: string,
  refusals: Refusals<R>,
): Promise<{ kind: 'ok' } | { kind: 'password'; reason: string } | R> {
  const answer = await post(path, { token, password });
  if (answer.status === 204) return { kind: 'ok' };
  if (answer.status === 400 && isBody(answer.body) && isBody(answer.body.errors) && isText(answer.body.errors.password)) {
    return { kind: 'password', reason: answer.body.errors.password };
  }
  return refusalOf(refusals, path, answer);
}

export const previewInvitation = (token: string) => previewLink('/api/invitations/preview', token, isPreview, REFUSALS);

export const acceptInvitation = (token: string, password: string) => sendPassword('/api/invitations/accept', token, password, REFUSALS);

async function withTimeout<T>(work: (signal: AbortSignal) => Promise<T>): Promise<T> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), API_TIMEOUT_MS);
  try {
    return await work(controller.signal);
  } finally {
    clearTimeout(timer);
  }
}
