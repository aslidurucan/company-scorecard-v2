import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { callsTo, deferred, json, problem, profileOf, renderWithAuth, signedIn, type RoleName, type Route } from '../test/auth';
import { doruk, draft, listOf, lostRow, ownersOfSatis, quoteRoutes, rows, vega, vegaDetail, wonRow } from '../test/quotes';
import { QuotesPage } from './QuotesPage';

const as = (role: RoleName, name?: string): Record<string, Route> => ({ '/api/auth/refresh': () => signedIn('access-1', profileOf(role, name)) });
const show = (routes: Record<string, Route> = {}, selectedId: string | null = null) =>
  renderWithAuth(<QuotesPage selectedId={selectedId} />, { routes: { ...quoteRoutes(), ...routes } });
const cellsOf = (title: string) =>
  within(screen.getByRole('link', { name: title }).closest('tr')!)
    .getAllByRole('cell')
    .map((cell) => cell.textContent);

describe('sonuçlananlar ve kazanma oranı (spec 0006)', () => {
  const RATE = 'Bu çeyrek: 2 kazanılan · 1 kaybedilen · kazanma oranı %67 (tutar bazında %63)';
  const open = { total: '1375000.50', count: 3 };
  const optionsOf = (label: string) => within(screen.getByLabelText(label)).getAllByRole('option').map((option) => option.textContent);

  it('durum seçenekleri; dönem yalnız sonuçlananlarda, bu çeyrekle açılır (AC-12)', async () => {
    const user = userEvent.setup();
    show({
      '/api/quotes?status=SONUCLANAN&period=2026-Q4': () => json(200, listOf([wonRow, lostRow], open)),
      '/api/quotes?status=KAZANILDI&period=2026-Q3': () => json(200, listOf([], open)),
      '/api/quotes?status=SONUCLANAN&period=2026-Q3': () => json(200, listOf([], open)),
      '/api/quotes?status=TASLAK': () => json(200, listOf([draft], open)),
    });
    await screen.findByRole('link', { name: draft.title });
    expect(optionsOf('Durum')).toEqual([
      'Tüm açık teklifler', 'Taslak', 'Gönderildi', 'Revizyonda', 'Sonuçlananlar', 'Kazanıldı', 'Kaybedildi', 'Vazgeçildi',
    ]);
    expect(screen.queryByLabelText('Sonuçlandığı dönem')).toBeNull();

    await user.selectOptions(screen.getByLabelText('Durum'), 'Sonuçlananlar');
    await screen.findByRole('link', { name: wonRow.title });
    expect(cellsOf(wonRow.title)).toEqual(['Kontrol Paneli YenilemeTKF-2026-036 · R1 · Derya Akın', 'Liman İşletmesi', '₺285.000', 'KAZANILDI → İŞ-003', '—']);
    expect(cellsOf(lostRow.title).slice(3)).toEqual(['KAYBEDİLDİ', '—']);
    expect(screen.getByLabelText('Sonuçlandığı dönem')).toHaveDisplayValue('2026 4. çeyrek');
    expect(optionsOf('Sonuçlandığı dönem')).toEqual([
      '2026 4. çeyrek', '2026 3. çeyrek', '2026 2. çeyrek', '2026 1. çeyrek', '2025 4. çeyrek', '2025 3. çeyrek', '2025 2. çeyrek', '2025 1. çeyrek', 'Tümü',
    ]);
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Açık teklifler — ₺1.375.000,50');

    await user.selectOptions(screen.getByLabelText('Sonuçlandığı dönem'), '2026 3. çeyrek');
    expect(await screen.findByText('Bu filtreye uyan teklif yok.')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Durum'), 'Kazanıldı');
    expect(screen.getByLabelText('Sonuçlandığı dönem')).toHaveDisplayValue('2026 3. çeyrek');

    await user.selectOptions(screen.getByLabelText('Durum'), 'Taslak');
    expect(await screen.findByRole('link', { name: draft.title })).toBeInTheDocument();
    expect(screen.queryByLabelText('Sonuçlandığı dönem')).toBeNull();
  }, 15_000); // many steps for a busy machine

  it('dönem Tümü ve sorumlu birlikte süzer (AC-12)', async () => {
    const user = userEvent.setup();
    show({
      '/api/quotes?status=KAYBEDILDI&period=2026-Q4': () => json(200, listOf([], open)),
      '/api/quotes?status=KAYBEDILDI': () => json(200, listOf([lostRow], open)),
      '/api/quotes?status=KAYBEDILDI&owner=u-selim': () => json(200, listOf([], open)),
    });
    await screen.findByRole('link', { name: draft.title });

    await user.selectOptions(screen.getByLabelText('Durum'), 'Kaybedildi');
    await screen.findByText('Bu filtreye uyan teklif yok.');
    await user.selectOptions(screen.getByLabelText('Sonuçlandığı dönem'), 'Tümü');
    expect(await screen.findByRole('link', { name: lostRow.title })).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Sorumlu'), 'Selim Boreas');
    expect(await screen.findByText('Bu filtreye uyan teklif yok.')).toBeInTheDocument();
  }, 15_000);

  it('ilk liste gelmeden Sonuçlananlar seçilirse dönem yine bu çeyrektir', async () => {
    const user = userEvent.setup();
    const { fetchMock } = show({ '/api/quotes?status=SONUCLANAN&period=2026-Q4': () => json(200, listOf([wonRow], open)) });

    await user.selectOptions(await screen.findByLabelText('Durum'), 'Sonuçlananlar');

    expect(await screen.findByRole('link', { name: wonRow.title })).toBeInTheDocument();
    expect(screen.getByLabelText('Sonuçlandığı dönem')).toHaveDisplayValue('2026 4. çeyrek');
    expect(callsTo(fetchMock, '/api/quotes?status=SONUCLANAN')).toHaveLength(0);
  });

  it('açık teklif yok: Sonuçlananları göster; filtreler durur (AC-17)', async () => {
    const user = userEvent.setup();
    show({
      '/api/quotes': () => json(200, listOf([], { total: '0.00', hasAny: true })),
      '/api/quotes?status=SONUCLANAN&period=2026-Q4': () => json(200, listOf([wonRow], { total: '0.00', count: 0, hasAny: true })),
    });

    expect(await screen.findByText('Açık teklif yok.')).toBeInTheDocument();
    expect(screen.queryByText('Henüz teklif yok')).toBeNull();
    expect(screen.getByLabelText('Durum')).toHaveValue('');
    await user.click(screen.getByRole('button', { name: 'Sonuçlananları göster' }));
    expect(await screen.findByRole('link', { name: wonRow.title })).toBeInTheDocument();
    expect(screen.getByLabelText('Durum')).toHaveDisplayValue('Sonuçlananlar');
    expect(screen.getByLabelText('Durum')).toHaveFocus(); // the button went away (AC-18)
  });

  it('kazanma oranı sunucudan gelir, filtre değiştirmez (AC-13)', async () => {
    const user = userEvent.setup();
    show({ '/api/quotes?status=TASLAK': () => json(200, listOf([draft], open)) });

    expect(await screen.findByText(RATE)).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Durum'), 'Taslak');
    await screen.findByRole('table', { name: '1 teklif' });
    expect(screen.getByText(RATE)).toBeInTheDocument();
  });

  it.each([
    ['oran yoksa —', { won: 0, lost: 0, byCount: null, byAmount: null }, 'Bu çeyrek: 0 kazanılan · 0 kaybedilen · kazanma oranı — (tutar bazında —)'],
    ['yalnız kayıp varken %0', { won: 0, lost: 1, byCount: 0, byAmount: 0 }, 'Bu çeyrek: 0 kazanılan · 1 kaybedilen · kazanma oranı %0 (tutar bazında %0)'],
  ])('%s (AC-13)', async (_, rate, text) => {
    show({ '/api/quotes': () => json(200, listOf(rows, { rate })) });

    expect(await screen.findByText(text)).toBeInTheDocument();
  });
});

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
    expect(await screen.findByText('Bu filtreye uyan teklif yok.')).toBeInTheDocument();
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
