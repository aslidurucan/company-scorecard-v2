import type { JobDetail, JobList, JobRow } from '../jobs/jobsApi';

/** The mockup's jobs, as the API answers them. */
export const panel: JobRow = {
  id: 'j-3', number: 'İŞ-003', title: 'Kontrol Paneli Yenileme', customer: 'Liman İşletmesi',
  contractAmount: '285000.00', distribution: 'ESIT_TAKSIT', lineCount: 5, status: 'AKTIF', owner: 'Derya Akın',
};
/** Someone else's job, as Satış sees it. */
export const pano: JobRow = {
  id: 'j-2', number: 'İŞ-002', title: 'Pano Bakımı', customer: 'Kuzey Enerji',
  contractAmount: '300000.50', distribution: 'TEK_SEFERLIK', lineCount: 1, status: 'AKTIF', owner: null,
};
export const hat: JobRow = {
  id: 'j-1', number: 'İŞ-001', title: 'Hat Devreye Alma', customer: 'Doruk Gıda',
  contractAmount: '640000.00', distribution: 'ELLE', lineCount: 4, status: 'AKTIF', owner: 'Selim Boreas',
};

export const jobsOf = (items: JobRow[], rest: Partial<JobList> = {}): JobList => ({ count: items.length, items, next: null, ...rest });

export const panelDetail: JobDetail = {
  id: 'j-3', number: 'İŞ-003', title: 'Kontrol Paneli Yenileme', customer: 'Liman İşletmesi', contractAmount: '285000.00',
  distribution: 'ESIT_TAKSIT', status: 'AKTIF', openedOn: '2026-12-01',
  lines: ['2026-12', '2027-01', '2027-02', '2027-03', '2027-04'].map((period) => ({ period, amount: '57000.00', status: 'BEKLIYOR' })),
  total: '285000.00', owner: 'Derya Akın', quote: { id: 'q-36', number: 'TKF-2026-036', revision: 1 },
};
