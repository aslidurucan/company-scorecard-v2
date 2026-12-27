import { get, isBody, isNullOr, isNumber, isText, listOf, oneOf, texts } from '../api';
import type { AuthClient } from '../auth/authClient';
import type { Distribution } from '../quotes/quotesApi';

/** The endpoints of İşler ve Gelir (spec 0006, Req 7). */
export type JobStatus = 'AKTIF';
export type LineStatus = 'BEKLIYOR';

export interface JobRow {
  id: string;
  number: string;
  title: string;
  customer: string;
  contractAmount: string;
  distribution: Distribution;
  /** How many months the amount is spread over. */
  lineCount: number;
  status: JobStatus;
  /** null: the user may not see the job's quote, nor whose it is. */
  owner: string | null;
}

export interface JobList {
  /** Every job, on all pages. */
  count: number;
  items: JobRow[];
  next: string | null;
}

export interface JobDetail {
  id: string;
  number: string;
  title: string;
  customer: string;
  contractAmount: string;
  distribution: Distribution;
  status: JobStatus;
  openedOn: string;
  lines: { period: string; amount: string; status: LineStatus }[];
  total: string;
  owner: string | null;
  quote: { id: string; number: string; revision: number } | null;
}

const isDistribution = oneOf('TEK_SEFERLIK', 'ESIT_TAKSIT', 'ELLE');
const isStatus = oneOf('AKTIF');

const isRow = (row: unknown): row is JobRow =>
  isBody(row) &&
  texts(row, 'id', 'number', 'title', 'customer', 'contractAmount') &&
  isDistribution(row.distribution) &&
  isNumber(row.lineCount) &&
  isStatus(row.status) &&
  isNullOr(isText)(row.owner);

const isList = (body: unknown): body is JobList =>
  isBody(body) && isNumber(body.count) && listOf(body.items, isRow) && isNullOr(isText)(body.next);

const isLine = (line: unknown): line is JobDetail['lines'][number] =>
  isBody(line) && texts(line, 'period', 'amount') && oneOf('BEKLIYOR')(line.status);
const isQuote = (quote: unknown): quote is NonNullable<JobDetail['quote']> =>
  isBody(quote) && texts(quote, 'id', 'number') && isNumber(quote.revision);

const isDetail = (body: unknown): body is JobDetail =>
  isBody(body) &&
  texts(body, 'id', 'number', 'title', 'customer', 'contractAmount', 'openedOn', 'total') &&
  isDistribution(body.distribution) &&
  isStatus(body.status) &&
  listOf(body.lines, isLine) &&
  body.lines.length > 0 &&
  isNullOr(isText)(body.owner) &&
  isNullOr(isQuote)(body.quote);

export const fetchJobs = (client: AuthClient, before: string | null = null) =>
  get(client, before ? `/api/jobs?${new URLSearchParams({ before })}` : '/api/jobs', isList);

export const fetchJob = (client: AuthClient, id: string) => get(client, `/api/jobs/${encodeURIComponent(id)}`, isDetail);
