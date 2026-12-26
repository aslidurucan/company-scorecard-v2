import type { QuoteDetail, QuoteList, QuoteRow } from '../quotes/quotesApi';
import { json, type Route } from './auth';

/** The mockup's quotes, as the API answers them. */
export const draft: QuoteRow = {
  id: 'q-46', number: 'TKF-2026-046', revision: 0, title: 'Saha Veri Toplama', customer: 'Meridyen Tarım',
  amount: '260000.00', status: 'TASLAK', ageDays: 0, expired: false, owner: 'Derya Akın',
};
export const vega: QuoteRow = {
  id: 'q-41', number: 'TKF-2026-041', revision: 2, title: 'Depo Otomasyon Sistemi', customer: 'Vega Lojistik',
  amount: '395000.50', status: 'REVIZYONDA', ageDays: 21, expired: false, owner: 'Derya Akın',
};
export const doruk: QuoteRow = {
  id: 'q-39', number: 'TKF-2026-039', revision: 1, title: 'Hat Modernizasyonu', customer: 'Doruk Gıda',
  amount: '720000.00', status: 'GONDERILDI', ageDays: 33, expired: true, owner: 'Selim Boreas',
};
export const rows = [draft, vega, doruk];

export const listOf = (items: QuoteRow[], rest: Partial<QuoteList> = {}): QuoteList => ({
  total: '1375000.50', count: items.length, matching: items.length, items, next: null, ...rest,
});

export const vegaDetail: QuoteDetail = {
  id: 'q-41', number: 'TKF-2026-041', title: 'Depo Otomasyon Sistemi', customerId: 'c-2', customer: 'Vega Lojistik',
  ownerId: 'u-derya', owner: 'Derya Akın', status: 'REVIZYONDA', ageDays: 21, expired: false, version: 5,
  actions: ['send', 'revise'],
  revisions: [
    { number: 2, amount: '395000.50', validUntil: '2026-12-28', note: 'Ödeme 3 taksite bölündü', date: '2026-11-28' },
    { number: 1, amount: '420000.00', validUntil: '2026-12-21', note: 'Kapsamdan saha eğitimi çıktı', date: '2026-11-21' },
    { number: 0, amount: '450000.00', validUntil: '2026-12-12', note: null, date: '2026-11-12' },
  ],
};
export const sentDetail: QuoteDetail = { ...vegaDetail, status: 'GONDERILDI', version: 6, actions: ['revise'] };
export const draftDetail: QuoteDetail = {
  id: 'q-46', number: 'TKF-2026-046', title: 'Saha Veri Toplama', customerId: 'c-1', customer: 'Meridyen Tarım',
  ownerId: 'u-derya', owner: 'Derya Akın', status: 'TASLAK', ageDays: 0, expired: false, version: 3,
  actions: ['edit', 'send'],
  revisions: [{ number: 0, amount: '260000.00', validUntil: '2026-12-31', note: 'İki saha', date: '2026-12-20' }],
};

export const selim = { id: 'u-selim', name: 'Selim Boreas' };
export const derya = { id: 'u-derya', name: 'Derya Akın' };
/** What Sahip gets; Satış gets only itself and no filter. */
export const ownersOfSahip = { selectable: [selim, derya], filter: [derya, selim] };
export const ownersOfSatis = { selectable: [derya], filter: [] };

export const quoteRoutes = (owners: object = ownersOfSahip): Record<string, Route> => ({
  '/api/quotes': () => json(200, listOf(rows)),
  '/api/quotes/owners': () => json(200, owners),
});

export const refusedFields = (errors: Record<string, string>) =>
  json(400, { type: 'urn:scorecard:validation', title: 'validation', status: 400, errors });

export const bodyOf = (init: RequestInit | undefined): unknown => JSON.parse(String(init?.body));
