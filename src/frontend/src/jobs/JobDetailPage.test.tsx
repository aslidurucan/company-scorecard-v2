import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { deferred, json, problem, renderWithAuth, type Route } from '../test/auth';
import { panelDetail } from '../test/jobs';
import { JobDetailPage } from './JobDetailPage';

const show = (route: Route) => renderWithAuth(<JobDetailPage id="j-3" />, { routes: { '/api/jobs/j-3': route } });

describe('JobDetailPage (spec 0006)', () => {
  it('iş bilgisi, kaynak teklif ve toplamıyla gelir planı (AC-16)', async () => {
    show(() => json(200, panelDetail));

    expect(await screen.findByRole('heading', { level: 1, name: 'İŞ-003 · Kontrol Paneli Yenileme' })).toBeInTheDocument();
    expect(screen.getByText(/^Kaynak teklif:/)).toHaveTextContent('Kaynak teklif: TKF-2026-036 · R1 · Liman İşletmesi · sorumlu: Derya Akın');
    expect(screen.getByRole('link', { name: 'TKF-2026-036 · R1' })).toHaveAttribute('href', '/teklifler/q-36');
    const info = screen.getByRole('region', { name: 'İş bilgisi' });
    expect(within(info).getAllByRole('definition').map((value) => value.textContent)).toEqual([
      'Aktif', '₺285.000 (KDV hariç)', '01.12.2026', 'Aralık 2026', '5 eşit taksit',
    ]);
    const table = screen.getByRole('table', { name: 'Gelir planı — 5 eşit taksit' });
    expect(within(table).getAllByRole('columnheader').map((header) => header.textContent)).toEqual(['DÖNEM', 'PLANLANAN', 'DURUM']);
    expect(within(table).getAllByRole('row').slice(1).map((row) => row.textContent)).toEqual([
      'Aralık 2026₺57.000BEKLİYOR', 'Ocak 2027₺57.000BEKLİYOR', 'Şubat 2027₺57.000BEKLİYOR', 'Mart 2027₺57.000BEKLİYOR', 'Nisan 2027₺57.000BEKLİYOR',
      'Toplam₺285.000',
    ]);
    expect(screen.getByRole('link', { name: '← İşler' })).toHaveAttribute('href', '/isler');
  });

  it('Satış, başkasının işi: sorumlu ve kaynak teklif yazmaz (AC-11)', async () => {
    show(() => json(200, { ...panelDetail, owner: null, quote: null }));

    await screen.findByRole('heading', { level: 1, name: 'İŞ-003 · Kontrol Paneli Yenileme' });
    expect(screen.getByText('Liman İşletmesi')).toBeInTheDocument();
    expect(screen.queryByText(/sorumlu|Kaynak teklif/)).toBeNull();
    expect(screen.queryByText(/TKF-/)).toBeNull();
  });

  it('bulunamadı (AC-17)', async () => {
    show(() => problem(404, 'urn:scorecard:not-found'));

    expect(await screen.findByRole('heading', { level: 1, name: 'İş bulunamadı' })).toBeInTheDocument();
  });

  it('403 → yetki yok (AC-17)', async () => {
    show(() => problem(403, 'x'));

    expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
  });

  it('yükleniyor, hata → Tekrar dene (AC-17)', async () => {
    const user = userEvent.setup();
    const slow = deferred<Response>();
    const answers = [slow.promise, json(200, panelDetail)];
    show(() => answers.shift()!);

    expect(await screen.findByRole('status')).toHaveTextContent('İş yükleniyor…');
    slow.resolve(problem(500, 'x'));
    expect(await screen.findByRole('alert')).toHaveTextContent('İş yüklenemedi');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    const heading = await screen.findByRole('heading', { level: 1, name: 'İŞ-003 · Kontrol Paneli Yenileme' });
    await waitFor(() => expect(heading).toHaveFocus());
  });
});
