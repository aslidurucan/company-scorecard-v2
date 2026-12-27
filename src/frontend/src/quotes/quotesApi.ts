import { get, isBody, isNullOr, isNumber, isText, listOf, oneOf, send, texts } from '../api';
import type { AuthClient } from '../auth/authClient';

export type { Answer, SaveAnswer } from '../api';

/** The endpoints of Teklif Hattı (specs 0004 and 0006). Money and days arrive as text: "395000.00", "2026-12-31". */
export const OPEN_STATUSES = ['TASLAK', 'GONDERILDI', 'REVIZYONDA'] as const;
export const CLOSED_STATUSES = ['KAZANILDI', 'KAYBEDILDI', 'VAZGECILDI'] as const;
/** The status filter's "Sonuçlananlar": every closed quote. */
export const ALL_CLOSED = 'SONUCLANAN';
export const LOSS_REASONS = ['FIYAT', 'RAKIP', 'ZAMANLAMA', 'DIGER'] as const;

export type QuoteStatus = (typeof OPEN_STATUSES)[number] | (typeof CLOSED_STATUSES)[number];
export type LossReason = (typeof LOSS_REASONS)[number];
export type QuoteAction = 'edit' | 'send' | 'revise';
export type QuoteOutcome = 'win' | 'lose' | 'abandon';

export const isClosedView = (status: string): boolean => status === ALL_CLOSED || (CLOSED_STATUSES as readonly string[]).includes(status);

/** The job a won quote opened. */
export interface JobRef {
  id: string;
  number: string;
}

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
  closedOn: string | null;
  job: JobRef | null;
}

/** This quarter's; whole percents, null when nothing was won or lost. */
export interface WinRate {
  won: number;
  lost: number;
  byCount: number | null;
  byAmount: number | null;
}

export interface QuoteList {
  /** Every open quote the user sees, whatever the filter. */
  total: string;
  count: number;
  /** How many match the filter, on all pages. */
  matching: number;
  items: QuoteRow[];
  next: string | null;
  /** The user sees some quote, open or closed. */
  hasAny: boolean;
  rate: WinRate;
  /** What the period filter offers: "2026-Q4" (this quarter) first. */
  quarters: string[];
}

export interface QuoteFilter {
  status: string;
  owner: string;
  /** For closed quotes: a quarter, or empty for any; null: this quarter, which only the server can name. */
  period: string | null;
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
  /** How the user may close it now. */
  outcomes: QuoteOutcome[];
  closedOn: string | null;
  lossReason: LossReason | null;
  closingNote: string | null;
  job: JobRef | null;
  /** "2026-12", by the server's clock: the first month a plan may start in. */
  thisMonth: string;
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

export type Distribution = 'TEK_SEFERLIK' | 'ESIT_TAKSIT' | 'ELLE';

/** The revenue plan as chosen; only what the distribution uses is filled. */
export interface PlanInput {
  distribution: Distribution;
  firstMonth: string | null;
  count: string | null;
  lines: { month: string; amount: string | null }[] | null;
}

/** The plan a win would save; the server has done all the arithmetic. */
export interface PlanPreview {
  lines: { period: string; amount: string }[];
  total: string;
  /** How far the total is from the contract amount; no sign. */
  difference: string;
  /** null: it matches and can be saved. */
  direction: 'short' | 'over' | null;
}

const isStatus = oneOf(...OPEN_STATUSES, ...CLOSED_STATUSES);
const isJob = (value: unknown): value is JobRef => isBody(value) && texts(value, 'id', 'number');

const isRow = (row: unknown): row is QuoteRow =>
  isBody(row) &&
  texts(row, 'id', 'number', 'title', 'customer', 'amount', 'owner') &&
  isNumber(row.revision) &&
  isNumber(row.ageDays) &&
  isStatus(row.status) &&
  typeof row.expired === 'boolean' &&
  isNullOr(isText)(row.closedOn) &&
  isNullOr(isJob)(row.job);

const isRate = (value: unknown): value is WinRate =>
  isBody(value) &&
  isNumber(value.won) &&
  isNumber(value.lost) &&
  isNullOr(isNumber)(value.byCount) &&
  isNullOr(isNumber)(value.byAmount);

const isList = (body: unknown): body is QuoteList =>
  isBody(body) &&
  isText(body.total) &&
  isNumber(body.count) &&
  isNumber(body.matching) &&
  listOf(body.items, isRow) &&
  isNullOr(isText)(body.next) &&
  typeof body.hasAny === 'boolean' &&
  isRate(body.rate) &&
  listOf(body.quarters, isText);

const isOwner = (value: unknown): value is Owner => isBody(value) && texts(value, 'id', 'name');
const isOwners = (body: unknown): body is Owners =>
  isBody(body) && listOf(body.selectable, isOwner) && listOf(body.filter, isOwner);

const isRevision = (value: unknown): value is QuoteRevision =>
  isBody(value) && isNumber(value.number) && texts(value, 'amount', 'validUntil', 'date') && isNullOr(isText)(value.note);

const isDetail = (body: unknown): body is QuoteDetail =>
  isBody(body) &&
  texts(body, 'id', 'number', 'title', 'customerId', 'customer', 'ownerId', 'owner', 'thisMonth') &&
  isStatus(body.status) &&
  isNumber(body.ageDays) &&
  isNumber(body.version) &&
  typeof body.expired === 'boolean' &&
  listOf(body.actions, isText as (item: unknown) => item is QuoteAction) &&
  listOf(body.revisions, isRevision) &&
  body.revisions.length > 0 &&
  listOf(body.outcomes, isText as (item: unknown) => item is QuoteOutcome) &&
  isNullOr(isText)(body.closedOn) &&
  isNullOr(oneOf(...LOSS_REASONS))(body.lossReason) &&
  isNullOr(isText)(body.closingNote) &&
  isNullOr(isJob)(body.job);

const isCustomer = (value: unknown): value is Customer => isBody(value) && texts(value, 'id', 'title');
const isSaved = (body: unknown): body is { id: string } => isBody(body) && isText(body.id);
const isWon = (body: unknown): body is { id: string; job: JobRef } => isBody(body) && isText(body.id) && isJob(body.job);

const isPlanLine = (value: unknown): value is PlanPreview['lines'][number] => isBody(value) && texts(value, 'period', 'amount');
const isPreview = (body: unknown): body is PlanPreview =>
  isBody(body) &&
  listOf(body.lines, isPlanLine) &&
  texts(body, 'total', 'difference') &&
  isNullOr(oneOf('short', 'over'))(body.direction);

const quotePath = (id: string) => `/api/quotes/${encodeURIComponent(id)}`;

export function fetchQuotes(client: AuthClient, filter: QuoteFilter, before: string | null = null) {
  const query = new URLSearchParams();
  if (filter.status) query.set('status', filter.status);
  if (filter.period) query.set('period', filter.period);
  if (filter.owner) query.set('owner', filter.owner);
  if (before) query.set('before', before);
  return get(client, query.size > 0 ? `/api/quotes?${query}` : '/api/quotes', isList);
}

export const fetchOwners = (client: AuthClient) => get(client, '/api/quotes/owners', isOwners);

export const fetchQuote = (client: AuthClient, id: string) => get(client, quotePath(id), isDetail);

export const searchCustomers = (client: AuthClient, text: string) =>
  get(client, `/api/customers?${new URLSearchParams({ q: text })}`, (body): body is Customer[] => listOf(body, isCustomer));

export const openQuote = (client: AuthClient, fields: QuoteFields) => send(client, 'POST', '/api/quotes', fields, isSaved);

export const editDraft = (client: AuthClient, id: string, version: number, fields: QuoteFields) =>
  send(client, 'PUT', `${quotePath(id)}/draft`, { version, ...fields }, isSaved);

export const sendQuote = (client: AuthClient, id: string, version: number) =>
  send(client, 'POST', `${quotePath(id)}/send`, { version }, isSaved);

export const addRevision = (client: AuthClient, id: string, version: number, terms: QuoteTerms) =>
  send(client, 'POST', `${quotePath(id)}/revisions`, { version, ...terms }, isSaved);

export const loseQuote = (client: AuthClient, id: string, version: number, reason: string | null, note: string) =>
  send(client, 'POST', `${quotePath(id)}/lose`, { version, reason, note }, isSaved);

export const abandonQuote = (client: AuthClient, id: string, version: number, note: string) =>
  send(client, 'POST', `${quotePath(id)}/abandon`, { version, note }, isSaved);

export const previewWin = (client: AuthClient, id: string, version: number, plan: PlanInput) =>
  send(client, 'POST', `${quotePath(id)}/win/preview`, { version, ...plan }, isPreview);

export const winQuote = (client: AuthClient, id: string, version: number, plan: PlanInput) =>
  send(client, 'POST', `${quotePath(id)}/win`, { version, ...plan }, isWon);

