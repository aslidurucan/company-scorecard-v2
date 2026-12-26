import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { callsTo, deferred, json, problem, profileOf, renderWithAuth, signedIn, type RoleName, type Route } from '../test/auth';
import { doruk, draft, listOf, ownersOfSatis, quoteRoutes, rows, vega, vegaDetail } from '../test/quotes';
import { QuotesPage } from './QuotesPage';

const as = (role: RoleName, name?: string): Record<string, Route> => ({ '/api/auth/refresh': () => signedIn('access-1', profileOf(role, name)) });
const show = (routes: Record<string, Route> = {}, selectedId: string | null = null) =>
  renderWithAuth(<QuotesPage selectedId={selectedId} />, { routes: { ...quoteRoutes(), ...routes } });
const cellsOf = (title: string) =>
  within(screen.getByRole('link', { name: title }).closest('tr')!)
    .getAllByRole('cell')
    .map((cell) => cell.textContent);

describe('QuotesPage (spec 0004)', () => {
  it('liste: toplam, sayı, satır alanları ve sıra (AC-10, AC-14)', async () => {
    show();

    expect(await screen.findByRole('heading', { level: 1, name: 'Açık teklifler — ₺1.375.000,50' })).toBeInTheDocument();
    expect(screen.getByText('3 açık teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(cellsOf(draft.title)).toEqual(['Saha Veri ToplamaTKF-2026-046 · R0 · Derya Akın', 'Meridyen Tarım', '₺260.000', 'TASLAK', 'bugün']);
    expect(cellsOf(vega.title)).toEqual(['Depo Otomasyon SistemiTKF-2026-041 · R2 · Derya Akın', 'Vega Lojistik', '₺395.000,50', 'REVİZYONDA', '21 g']);
    expect(cellsOf(doruk.title)).toEqual(['Hat ModernizasyonuTKF-2026-039 · R1 · Selim Boreas', 'Doruk Gıda', '₺720.000', 'GÖNDERİLDİSÜRESİ DOLDU', '33 g']);
    expect(within(screen.getByRole('table')).getAllByRole('link').map((link) => link.textContent)).toEqual(rows.map((row) => row.title));
    expect(screen.getByText('Ayrıntısını ve revizyon geçmişini görmek için bir teklif seçin.')).toBeInTheDocument();
  });

  it('caption, th scope (AC-15)', async () => {
    show();

    expect(await screen.findByRole('table', { name: '3 teklif' })).toBeInTheDocument();
    const headers = screen.getAllByRole('columnheader');
    expect(headers.map((header) => header.textContent)).toEqual(['TEKLİF', 'MÜŞTERİ', 'TUTAR', 'DURUM', 'YAŞ']);
    for (const header of headers) expect(header).toHaveAttribute('scope', 'col');
  });

  it('Satış: sorumlu filtresi ve adı yok; + Yeni teklif var', async () => {
    show({ ...quoteRoutes(ownersOfSatis), ...as('Satış', 'Derya Akın') });

    await screen.findByRole('link', { name: draft.title });
    expect(screen.queryByLabelText('Sorumlu')).toBeNull();
    expect(cellsOf(draft.title)[0]).toBe('Saha Veri ToplamaTKF-2026-046 · R0');
    expect(screen.getByRole('link', { name: '+ Yeni teklif' })).toHaveAttribute('href', '/teklifler/yeni');
  });

  it('Finans: iki filtre var, + Yeni teklif yok', async () => {
    show(as('Finans'));

    expect(await screen.findByLabelText('Sorumlu')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: '+ Yeni teklif' })).toBeNull();
  });

  it('filtreler birlikte uygulanır, toplam değişmez; sonuç boşsa Filtreyi temizle (AC-10)', async () => {
    const user = userEvent.setup();
    const all = { total: '1375000.50', count: 3 };
    show({
      '/api/quotes?status=TASLAK': () => json(200, listOf([draft], all)),
      '/api/quotes?status=TASLAK&owner=u-selim': () => json(200, listOf([], all)),
    });

    await user.selectOptions(await screen.findByLabelText('Durum'), 'Taslak');
    expect(await screen.findByRole('table', { name: '1 teklif' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Açık teklifler — ₺1.375.000,50');

    await user.selectOptions(screen.getByLabelText('Sorumlu'), 'Selim Boreas');
    expect(await screen.findByText('Bu filtreye uyan açık teklif yok.')).toBeInTheDocument();
    expect(screen.getByText('3 açık teklif · Tüm tutarlar KDV hariç')).toBeInTheDocument();
    expect(screen.queryByText('Henüz teklif yok')).toBeNull();

    await user.click(screen.getByRole('button', { name: 'Filtreyi temizle' }));
    expect(await screen.findByRole('table', { name: '3 teklif' })).toBeInTheDocument();
    expect(screen.getByLabelText('Durum')).toHaveValue('');
    expect(screen.getByLabelText('Sorumlu')).toHaveValue('');
  });

  it('geç gelen eski filtre yanıtı yenisini ezmez', async () => {
    const user = userEvent.setup();
    const slow = deferred<Response>();
    show({
      '/api/quotes?status=TASLAK': () => slow.promise,
      '/api/quotes?status=GONDERILDI': () => json(200, listOf([doruk], { count: 3 })),
    });
    const status = await screen.findByLabelText('Durum');
    await user.selectOptions(status, 'Taslak');
    await user.selectOptions(status, 'Gönderildi');
    await screen.findByRole('link', { name: doruk.title });

    slow.resolve(json(200, listOf([draft], { count: 3 })));
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(screen.getByRole('link', { name: doruk.title })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: draft.title })).toBeNull();
  });

  it('Daha fazla göster: sonrakileri ekler, toplam aynı; hata satırları silmez (AC-10)', async () => {
    const user = userEvent.setup();
    const pages = [problem(500, 'x'), json(200, listOf([doruk], { count: 3, matching: 3 }))];
    show({
      '/api/quotes': () => json(200, listOf([draft, vega], { count: 3, matching: 3, next: '2026-41' })),
      '/api/quotes?before=2026-41': () => pages.shift()!,
    });

    await user.click(await screen.findByRole('button', { name: 'Daha fazla göster' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Sonraki teklifler yüklenemedi.');
    expect(screen.getAllByRole('row')).toHaveLength(3);

    await user.click(screen.getByRole('button', { name: 'Daha fazla göster' }));
    expect(await screen.findByRole('link', { name: doruk.title })).toBeInTheDocument();
    expect(screen.getAllByRole('row')).toHaveLength(4);
    expect(screen.queryByRole('button', { name: 'Daha fazla göster' })).toBeNull();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByRole('table', { name: '3 teklif' })).toBeInTheDocument();
  });

  it.each([
    ['Satış', 'İlk teklifinizi "Yeni teklif" ile açın; açık teklifleriniz burada listelenir.', true],
    ['Finans', 'Satış ekibi teklif açtıkça burada listelenir.', false],
  ] as const)('boş (%s)', async (role, body, writes) => {
    show({ ...as(role), '/api/quotes': () => json(200, listOf([], { total: '0.00' })), '/api/quotes/owners': () => json(200, { selectable: [], filter: [] }) });

    expect(await screen.findByRole('heading', { level: 2, name: 'Henüz teklif yok' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: 'Açık teklifler — ₺0' })).toBeInTheDocument();
    expect(screen.getByText(body)).toBeInTheDocument();
    expect(screen.queryByRole('table')).toBeNull();
    expect(screen.queryByRole('link', { name: '+ Yeni teklif' }) !== null).toBe(writes);
  });

  it('yükleniyor: iskelet satırlar', async () => {
    show({ '/api/quotes': () => new Promise<Response>(() => undefined) });

    expect(await screen.findByRole('status')).toHaveTextContent('Teklifler yükleniyor…');
    expect(screen.getAllByTestId('skeleton-row').length).toBeGreaterThan(0);
    expect(screen.getByRole('heading', { level: 1, name: 'Açık teklifler' })).toBeInTheDocument();
  });

  it('hata → Tekrar dene', async () => {
    const user = userEvent.setup();
    const answers = [problem(503, 'urn:scorecard:unavailable'), json(200, listOf(rows))];
    show({ '/api/quotes': () => answers.shift()! });

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Teklifler yüklenemedi');
    await user.click(within(alert).getByRole('button', { name: 'Tekrar dene' }));
    expect(await screen.findByRole('link', { name: draft.title })).toBeInTheDocument();
  });

  it('403 → yetki yok', async () => {
    show({ '/api/quotes': () => problem(403, 'urn:scorecard:authz:forbidden') });

    expect(await screen.findByRole('heading', { level: 1, name: 'Bu sayfayı görme yetkiniz yok' })).toBeInTheDocument();
  });

  it('bulunamadı: liste kullanılmaya devam eder', async () => {
    const { fetchMock } = show({ '/api/quotes/yok': () => problem(404, 'urn:scorecard:not-found') }, 'yok');

    expect(await screen.findByRole('heading', { level: 2, name: 'Teklif bulunamadı' })).toBeInTheDocument();
    expect(screen.getByText('Aradığınız teklif yok ya da erişiminiz dışında.')).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: draft.title })).toBeInTheDocument();
    expect(callsTo(fetchMock, '/api/quotes')).toHaveLength(1);
  });

  it('kayıt sürerken filtre değişirse liste yeni filtreyle tazelenir (review round 1, L-1)', async () => {
    const user = userEvent.setup();
    const answer = deferred<Response>();
    const { fetchMock } = show(
      {
        '/api/quotes/q-41': () => json(200, vegaDetail),
        '/api/quotes/q-41/send': () => answer.promise,
        '/api/quotes?status=GONDERILDI': () => json(200, listOf([doruk], { count: 3 })),
      },
      'q-41',
    );
    await user.click(await screen.findByRole('button', { name: 'Gönderildi olarak işaretle' }));
    await user.selectOptions(screen.getByLabelText('Durum'), 'Gönderildi');
    await screen.findByRole('link', { name: doruk.title });

    answer.resolve(json(200, { id: 'q-41', number: 'TKF-2026-041', version: 6 }));

    await waitFor(() => expect(callsTo(fetchMock, '/api/quotes?status=GONDERILDI')).toHaveLength(2));
    expect(callsTo(fetchMock, '/api/quotes')).toHaveLength(1);
  });

  it('bulunamadı, liste boşken: teklif bir kez istenir (her istek olay kaydına düşer)', async () => {
    const { fetchMock } = show(
      { '/api/quotes': () => json(200, listOf([], { total: '0.00' })), '/api/quotes/yok': () => problem(404, 'urn:scorecard:not-found') },
      'yok',
    );

    expect(await screen.findByRole('heading', { level: 2, name: 'Henüz teklif yok' })).toBeInTheDocument();
    expect(await screen.findByRole('heading', { level: 2, name: 'Teklif bulunamadı' })).toBeInTheDocument();
    expect(callsTo(fetchMock, '/api/quotes/yok')).toHaveLength(1);
  });
});
