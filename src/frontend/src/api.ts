import type { AuthClient } from './auth/authClient';

/** What the screens share when they talk to the API (plan 0006): one timeout, one reading of the answers. */

/** 403 and 404 are answers, not errors. */
export type Answer<T> = { kind: 'ok'; data: T } | { kind: 'forbidden' } | { kind: 'not-found' };

/** Field → the server's reason ("required", "too-long", …). */
export type Errors = Partial<Record<string, string>>;

/**
 * conflict: the record is no longer what the user saw — another version ("stale"), or a state this change does not
 * fit ("invalid-state").
 */
export type SaveAnswer<T = { id: string }> =
  | Answer<T>
  | { kind: 'invalid'; errors: Errors }
  | { kind: 'conflict'; reason: 'stale' | 'invalid-state' };

/** After this long without an answer the screen shows the error state (as Karne). */
export const API_TIMEOUT_MS = 10_000;

export type Body = Record<string, unknown>;
export const isBody = (value: unknown): value is Body => typeof value === 'object' && value !== null;
export const isText = (value: unknown): value is string => typeof value === 'string';
export const isNumber = (value: unknown): value is number => typeof value === 'number';
export const texts = (body: Body, ...keys: string[]) => keys.every((key) => isText(body[key]));
export const isNullOr =
  <T>(valid: (item: unknown) => item is T) =>
  (value: unknown): value is T | null =>
    value === null || valid(value);
export const listOf = <T>(value: unknown, valid: (item: unknown) => item is T): value is T[] => Array.isArray(value) && value.every(valid);
export const oneOf =
  <T extends string>(...codes: T[]) =>
  (value: unknown): value is T =>
    (codes as unknown[]).includes(value);

/** Anything unexpected throws (the error state). */
async function call<T>(
  client: AuthClient,
  path: string,
  init: RequestInit,
  valid: (body: unknown) => body is T,
): Promise<Answer<T> | { kind: 'refused'; status: number; body: unknown }> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), API_TIMEOUT_MS);
  try {
    const response = await client.fetch(path, { ...init, signal: controller.signal });
    if (response.status === 403) return { kind: 'forbidden' };
    if (response.status === 404) return { kind: 'not-found' };
    const body: unknown = await response.json();
    if (!response.ok) return { kind: 'refused', status: response.status, body };
    if (!valid(body)) throw new Error(`${path} has an unexpected shape`);
    return { kind: 'ok', data: body };
  } finally {
    clearTimeout(timer);
  }
}

export async function get<T>(client: AuthClient, path: string, valid: (body: unknown) => body is T): Promise<Answer<T>> {
  const answer = await call(client, path, { headers: { Accept: 'application/json' } }, valid);
  if (answer.kind === 'refused') throw new Error(`${path} failed: ${answer.status}`);
  return answer;
}

export async function send<T>(
  client: AuthClient,
  method: 'POST' | 'PUT',
  path: string,
  body: object,
  valid: (body: unknown) => body is T,
): Promise<SaveAnswer<T>> {
  const headers = { Accept: 'application/json', 'Content-Type': 'application/json' };
  const answer = await call(client, path, { method, headers, body: JSON.stringify(body) }, valid);
  if (answer.kind !== 'refused') return answer;
  if (answer.status === 409) {
    const type = isBody(answer.body) ? answer.body.type : undefined;
    return { kind: 'conflict', reason: isText(type) && type.endsWith(':invalid-state') ? 'invalid-state' : 'stale' };
  }
  if (answer.status === 400 && isBody(answer.body) && isBody(answer.body.errors)) {
    return { kind: 'invalid', errors: answer.body.errors as Errors };
  }
  throw new Error(`${path} failed: ${answer.status}`);
}
