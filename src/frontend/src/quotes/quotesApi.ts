import type { AuthClient } from '../auth/authClient';

/** The endpoints of Teklif Hattı (spec 0004). Money and days arrive as text: "395000.00", "2026-12-31". */
export type QuoteStatus = 'TASLAK' | 'GONDERILDI' | 'REVIZYONDA';
export type QuoteAction = 'edit' | 'send' | 'revise';

export interface QuoteRow {
  id: string;
  number: string;
  revision: number;
  title: string;
  customer: string;
  amount: string;
  status: QuoteStatus;
  ageDays: number;
  expired: boolean;
  owner: string;
}

export interface QuoteList {
  /** Every open quote the user sees, whatever the filter. */
  total: string;
  count: number;
  /** How many match the filter, on all pages. */
  matching: number;
  items: QuoteRow[];
  next: string | null;
}

export interface QuoteFilter {
  status: string;
  owner: string;
}

export interface Owner {
  id: string;
  name: string;
}

export interface Owners {
  /** Whom the user may choose; the user themself is first. */
  selectable: Owner[];
  /** Whom the user may filter by; empty for a role that sees only its own quotes. */
  filter: Owner[];
}

export interface QuoteRevision {
  number: number;
  amount: string;
  validUntil: string;
  note: string | null;
  date: string;
}

export interface QuoteDetail {
  id: string;
  number: string;
  title: string;
  customerId: string;
  customer: string;
  ownerId: string;
  owner: string;
  status: QuoteStatus;
  ageDays: number;
  expired: boolean;
  version: number;
  actions: QuoteAction[];
  /** Newest first; the first one's amount and validity count. */
  revisions: QuoteRevision[];
}

export interface Customer {
  id: string;
  title: string;
}

export interface QuoteTerms {
  amount: string | null;
  validUntil: string | null;
  note: string | null;
}

export interface QuoteFields extends QuoteTerms {
  customerId: string | null;
  customerTitle: string | null;
  title: string;
  ownerId: string | null;
}

export type QuoteField = 'customer' | 'title' | 'amount' | 'validUntil' | 'note' | 'owner';
/** Field → the server's reason (required, too-long, invalid, out-of-range, past, unknown). */
export type FieldErrors = Partial<Record<QuoteField, string>>;

export type Answer<T> = { kind: 'ok'; data: T } | { kind: 'forbidden' } | { kind: 'not-found' };

/** conflict: the quote is no longer what the user saw — another version, or a state this change does not fit. */
export type SaveAnswer = Answer<{ id: string }> | { kind: 'invalid'; errors: FieldErrors } | { kind: 'conflict' };

/** After this long without an answer the screen shows the error state (as Karne). */
export const QUOTES_TIMEOUT_MS = 10_000;

type Body = Record<string, unknown>;
const isBody = (value: unknown): value is Body => typeof value === 'object' && value !== null;
const isText = (value: unknown): value is string => typeof value === 'string';
const isNumber = (value: unknown): value is number => typeof value === 'number';
const texts = (body: Body, ...keys: string[]) => keys.every((key) => isText(body[key]));
const listOf = <T>(value: unknown, valid: (item: unknown) => item is T): value is T[] => Array.isArray(value) && value.every(valid);

const isStatus = (value: unknown): value is QuoteStatus => value === 'TASLAK' || value === 'GONDERILDI' || value === 'REVIZYONDA';

const isRow = (row: unknown): row is QuoteRow =>
  isBody(row) &&
  texts(row, 'id', 'number', 'title', 'customer', 'amount', 'owner') &&
  isNumber(row.revision) &&
  isNumber(row.ageDays) &&
  isStatus(row.status) &&
  typeof row.expired === 'boolean';

const isList = (body: unknown): body is QuoteList =>
  isBody(body) &&
  isText(body.total) &&
  isNumber(body.count) &&
  isNumber(body.matching) &&
  listOf(body.items, isRow) &&
  (body.next === null || isText(body.next));

const isOwner = (value: unknown): value is Owner => isBody(value) && texts(value, 'id', 'name');
const isOwners = (body: unknown): body is Owners =>
  isBody(body) && listOf(body.selectable, isOwner) && listOf(body.filter, isOwner);

const isRevision = (value: unknown): value is QuoteRevision =>
  isBody(value) &&
  isNumber(value.number) &&
  texts(value, 'amount', 'validUntil', 'date') &&
  (value.note === null || isText(value.note));

const isDetail = (body: unknown): body is QuoteDetail =>
  isBody(body) &&
  texts(body, 'id', 'number', 'title', 'customerId', 'customer', 'ownerId', 'owner') &&
  isStatus(body.status) &&
  isNumber(body.ageDays) &&
  isNumber(body.version) &&
  typeof body.expired === 'boolean' &&
  listOf(body.actions, isText as (item: unknown) => item is QuoteAction) &&
  listOf(body.revisions, isRevision) &&
  body.revisions.length > 0;

const isCustomer = (value: unknown): value is Customer => isBody(value) && texts(value, 'id', 'title');
const isSaved = (body: unknown): body is { id: string } => isBody(body) && isText(body.id);

/** 403 and 404 are answers, not errors; anything else unexpected throws (the error state). */
async function call<T>(
  client: AuthClient,
  path: string,
  init: RequestInit,
  valid: (body: unknown) => body is T,
): Promise<Answer<T> | { kind: 'refused'; status: number; body: unknown }> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), QUOTES_TIMEOUT_MS);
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

async function get<T>(client: AuthClient, path: string, valid: (body: unknown) => body is T): Promise<Answer<T>> {
  const answer = await call(client, path, { headers: { Accept: 'application/json' } }, valid);
  if (answer.kind === 'refused') throw new Error(`${path} failed: ${answer.status}`);
  return answer;
}

async function save(client: AuthClient, method: 'POST' | 'PUT', path: string, body: object): Promise<SaveAnswer> {
  const headers = { Accept: 'application/json', 'Content-Type': 'application/json' };
  const answer = await call(client, path, { method, headers, body: JSON.stringify(body) }, isSaved);
  if (answer.kind !== 'refused') return answer;
  if (answer.status === 409) return { kind: 'conflict' };
  if (answer.status === 400 && isBody(answer.body) && isBody(answer.body.errors)) {
    return { kind: 'invalid', errors: answer.body.errors as FieldErrors };
  }
  throw new Error(`${path} failed: ${answer.status}`);
}

const quotePath = (id: string) => `/api/quotes/${encodeURIComponent(id)}`;

export function fetchQuotes(client: AuthClient, filter: QuoteFilter, before: string | null = null) {
  const query = new URLSearchParams();
  if (filter.status) query.set('status', filter.status);
  if (filter.owner) query.set('owner', filter.owner);
  if (before) query.set('before', before);
  return get(client, query.size > 0 ? `/api/quotes?${query}` : '/api/quotes', isList);
}

export const fetchOwners = (client: AuthClient) => get(client, '/api/quotes/owners', isOwners);

export const fetchQuote = (client: AuthClient, id: string) => get(client, quotePath(id), isDetail);

export const searchCustomers = (client: AuthClient, text: string) =>
  get(client, `/api/customers?${new URLSearchParams({ q: text })}`, (body): body is Customer[] => listOf(body, isCustomer));

export const openQuote = (client: AuthClient, fields: QuoteFields) => save(client, 'POST', '/api/quotes', fields);

export const editDraft = (client: AuthClient, id: string, version: number, fields: QuoteFields) =>
  save(client, 'PUT', `${quotePath(id)}/draft`, { version, ...fields });

export const sendQuote = (client: AuthClient, id: string, version: number) =>
  save(client, 'POST', `${quotePath(id)}/send`, { version });

export const addRevision = (client: AuthClient, id: string, version: number, terms: QuoteTerms) =>
  save(client, 'POST', `${quotePath(id)}/revisions`, { version, ...terms });
