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

const isMoment = (value: unknown) => isText(value) && !Number.isNaN(Date.parse(value));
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

export type LinkRefusal = { kind: 'invalid' } | { kind: 'unusable' } | { kind: 'rate-limited' };

const REFUSALS: Record<string, LinkRefusal> = {
  'urn:scorecard:invitations:invalid': { kind: 'invalid' },
  'urn:scorecard:invitations:unusable': { kind: 'unusable' },
  'urn:scorecard:invitations:rate-limited': { kind: 'rate-limited' },
};

/** The invited person has no session: a plain request, without a token or a cookie (plan 0008, L-5). */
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
function refusalOf(path: string, answer: { status: number; body: unknown }): LinkRefusal {
  const type = isBody(answer.body) && isText(answer.body.type) ? answer.body.type : '';
  const refusal = REFUSALS[type];
  if (!refusal) throw new Error(`${path} failed: ${answer.status}`);
  return refusal;
}

export async function previewInvitation(token: string): Promise<{ kind: 'ok'; data: InvitationPreview } | LinkRefusal> {
  const path = '/api/invitations/preview';
  const answer = await post(path, { token });
  if (answer.status !== 200) return refusalOf(path, answer);
  if (!isPreview(answer.body)) throw new Error(`${path} has an unexpected shape`);
  return { kind: 'ok', data: answer.body };
}

export async function acceptInvitation(token: string, password: string): Promise<{ kind: 'ok' } | { kind: 'password'; reason: string } | LinkRefusal> {
  const path = '/api/invitations/accept';
  const answer = await post(path, { token, password });
  if (answer.status === 204) return { kind: 'ok' };
  if (answer.status === 400 && isBody(answer.body) && isBody(answer.body.errors) && isText(answer.body.errors.password)) {
    return { kind: 'password', reason: answer.body.errors.password };
  }
  return refusalOf(path, answer);
}

async function withTimeout<T>(work: (signal: AbortSignal) => Promise<T>): Promise<T> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), API_TIMEOUT_MS);
  try {
    return await work(controller.signal);
  } finally {
    clearTimeout(timer);
  }
}
