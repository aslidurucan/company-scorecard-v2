import type { PlanPreview, QuoteDetail, QuoteList, QuoteRow } from '../quotes/quotesApi';
import { json, type Route } from './auth';

/** The mockup's quotes, as the API answers them. */
export const draft: QuoteRow = {
  id: 'q-46', number: 'TKF-2026-046', revision: 0, title: 'Saha Veri Toplama', customer: 'Meridyen Tarım',
  amount: '260000.00', status: 'TASLAK', ageDays: 0, expired: false, owner: 'Derya Akın', closedOn: null, job: null,
};
export const vega: QuoteRow = {
  id: 'q-41', number: 'TKF-2026-041', revision: 2, title: 'Depo Otomasyon Sistemi', customer: 'Vega Lojistik',
  amount: '395000.50', status: 'REVIZYONDA', ageDays: 21, expired: false, owner: 'Derya Akın', closedOn: null, job: null,
};
export const doruk: QuoteRow = {
  id: 'q-39', number: 'TKF-2026-039', revision: 1, title: 'Hat Modernizasyonu', customer: 'Doruk Gıda',
  amount: '720000.00', status: 'GONDERILDI', ageDays: 33, expired: true, owner: 'Selim Boreas', closedOn: null, job: null,
};
export const rows = [draft, vega, doruk];
export const wonRow: QuoteRow = {
  id: 'q-36', number: 'TKF-2026-036', revision: 1, title: 'Kontrol Paneli Yenileme', customer: 'Liman İşletmesi',
  amount: '285000.00', status: 'KAZANILDI', ageDays: 40, expired: false, owner: 'Derya Akın', closedOn: '2026-12-01', job: { id: 'j-3', number: 'İŞ-003' },
};
export const lostRow: QuoteRow = {
  id: 'q-34', number: 'TKF-2026-034', revision: 3, title: 'Enerji İzleme Yazılımı', customer: 'Atlas Tekstil',
  amount: '340000.00', status: 'KAYBEDILDI', ageDays: 45, expired: false, owner: 'Derya Akın', closedOn: '2026-11-24', job: null,
};

export const listOf = (items: QuoteRow[], rest: Partial<QuoteList> = {}): QuoteList => ({
  total: '1375000.50', count: items.length, matching: items.length, items, next: null, hasAny: items.length > 0 || (rest.count ?? 0) > 0,
  rate: { won: 2, lost: 1, byCount: 67, byAmount: 63 },
  quarters: ['2026-Q4', '2026-Q3', '2026-Q2', '2026-Q1', '2025-Q4', '2025-Q3', '2025-Q2', '2025-Q1'], ...rest,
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
  outcomes: [], closedOn: null, lossReason: null, closingNote: null, job: null, thisMonth: '2026-12',
};
export const sentDetail: QuoteDetail = { ...vegaDetail, status: 'GONDERILDI', version: 6, actions: ['revise'] };
export const draftDetail: QuoteDetail = {
  id: 'q-46', number: 'TKF-2026-046', title: 'Saha Veri Toplama', customerId: 'c-1', customer: 'Meridyen Tarım',
  ownerId: 'u-derya', owner: 'Derya Akın', status: 'TASLAK', ageDays: 0, expired: false, version: 3,
  actions: ['edit', 'send'],
  revisions: [{ number: 0, amount: '260000.00', validUntil: '2026-12-31', note: 'İki saha', date: '2026-12-20' }],
  outcomes: [], closedOn: null, lossReason: null, closingNote: null, job: null, thisMonth: '2026-12',
};
/** Closing a quote (spec 0006): what the server offers in each open state, and a closed one of each kind. */
export const draftToClose: QuoteDetail = { ...draftDetail, outcomes: ['abandon'] };
export const revisedToClose: QuoteDetail = { ...vegaDetail, outcomes: ['lose', 'abandon'] };
export const sentToClose: QuoteDetail = { ...sentDetail, outcomes: ['win', 'lose', 'abandon'] };
const closed: QuoteDetail = { ...sentDetail, version: 7, actions: [], closedOn: '2026-12-01' };
export const wonDetail: QuoteDetail = { ...closed, status: 'KAZANILDI', job: { id: 'j-3', number: 'İŞ-003' } };
export const lostDetail: QuoteDetail = { ...closed, status: 'KAYBEDILDI', lossReason: 'FIYAT', closingNote: 'Rakip yüzde on düşüktü' };
export const abandonedDetail: QuoteDetail = { ...closed, status: 'VAZGECILDI' };

/** The contract amount of sentToClose, 395.000,50 in two months. */
export const twoMonths: PlanPreview = {
  lines: [{ period: '2026-12', amount: '197500.25' }, { period: '2027-01', amount: '197500.25' }],
  total: '395000.50', difference: '0.00', direction: null,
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
