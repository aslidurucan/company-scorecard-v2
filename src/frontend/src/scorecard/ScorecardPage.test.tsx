import { act, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ScorecardPage } from './ScorecardPage';
import { SCORECARD_TIMEOUT_MS } from './scorecardApi';
import { headerOf, renderWithAuth } from '../test/auth';

/** Spec 0002: Karne needs a session; the test client signs in Selim Boreas (Boreas Mühendislik). */
const render = (ui: Parameters<typeof renderWithAuth>[0]) => renderWithAuth(ui);

const okResponse = (body: unknown) =>
  Promise.resolve(new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } }));
const emptyScorecard = { period: '2026 Q4', hasData: false, organizationName: 'Boreas Mühendislik' };

/** A fetch that never answers on its own but honours the abort signal, like a hung server. */
const hangingFetch = (_url: RequestInfo | URL, init?: RequestInit) =>
  new Promise<Response>((_resolve, reject) => {
    init?.signal?.addEventListener('abort', () => reject(new DOMException('aborted', 'AbortError')));
  });

describe('ScorecardPage', () => {
  it('dönem başlığı ve KDV notu (AC-3)', async () => {
    vi.stubGlobal('fetch', vi.fn(() => okResponse(emptyScorecard)));
    render(<ScorecardPage />);

    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(screen.getByText('Tüm tutarlar KDV hariç')).toBeInTheDocument();
    const [url, init] = vi.mocked(fetch).mock.calls[0]!;
    expect(url).toBe('/api/scorecard');
    expect(headerOf(init, 'Accept')).toBe('application/json');
    expect(headerOf(init, 'Authorization')).toBe('Bearer access-1'); // spec 0002: the session's token
  });

  it('boş durum: dört kart, grafik ve panel mesajları (AC-4)', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true, toFake: ['Date'] });
    vi.setSystemTime(new Date('2026-12-20T09:00:00Z'));
    vi.stubGlobal('fetch', vi.fn(() => okResponse(emptyScorecard)));
    render(<ScorecardPage />);
    await screen.findByText('Karne — 2026 Q4');

    const cards: Array<[string, string]> = [
      ['ÇEYREK HEDEFİ → GERÇEKLEŞEN', 'Henüz hedef girilmedi'],
      ['AÇIK TEKLİF HATTI', 'Yakında'], // spec 0004 Req 14: the real total comes with a later spec
      ['BU AY GELİR − GİDER', 'Henüz tahsilat veya gider yok'],
      ['GECİKEN TAHSİLAT', 'Geciken tahsilat yok'],
    ];
    for (const [title, hint] of cards) {
      const card = screen.getByRole('region', { name: title });
      expect(within(card).getByText('—')).toBeInTheDocument();
      expect(within(card).getByText(hint)).toBeInTheDocument();
    }
    expect(screen.getByText('Henüz gösterilecek veri yok')).toBeInTheDocument();
    expect(screen.getByText('Geciken tahsilat yok.')).toBeInTheDocument();
    expect(screen.getByRole('region', { name: 'GİDER DAĞILIMI — ARALIK' })).toHaveTextContent('Bu ay henüz gider girilmedi.');
    expect(screen.queryByRole('status')).toBeNull();
  });

  it('yükleniyor: iskelet göstergeleri (AC-5)', () => {
    vi.stubGlobal('fetch', vi.fn(hangingFetch));
    render(<ScorecardPage />);

    expect(screen.getByRole('status')).toHaveTextContent('Karne yükleniyor…');
    expect(screen.getByRole('region', { name: 'AÇIK TEKLİF HATTI' })).not.toHaveTextContent('—');
    expect(screen.queryByText('Henüz gösterilecek veri yok')).toBeNull();
  });

  it('hata: 500 yanıtı (AC-6, AC-8 role=alert)', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('{}', { status: 500 }))));
    render(<ScorecardPage />);

    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Karne yüklenemedi');
    expect(within(alert).getByRole('button', { name: 'Tekrar dene' })).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'AÇIK TEKLİF HATTI' })).toBeNull();
  });

  it('hata: 10 sn zaman aşımı, öncesinde yükleniyor (AC-6)', async () => {
    vi.useFakeTimers();
    vi.stubGlobal('fetch', vi.fn(hangingFetch));
    render(<ScorecardPage />);

    await act(async () => {
      await vi.advanceTimersByTimeAsync(SCORECARD_TIMEOUT_MS - 1);
    });
    expect(screen.getByRole('status')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1);
    });
    expect(screen.getByRole('alert')).toHaveTextContent('Karne yüklenemedi');
  });

  it('Tekrar dene başarılıysa boş durum (AC-6)', async () => {
    const fetchMock = vi
      .fn()
      .mockImplementationOnce(() => Promise.resolve(new Response('{}', { status: 503 })))
      .mockImplementationOnce(() => okResponse(emptyScorecard));
    vi.stubGlobal('fetch', fetchMock);
    const user = userEvent.setup();
    render(<ScorecardPage />);

    await user.click(await screen.findByRole('button', { name: 'Tekrar dene' }));

    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).toBeNull();
    expect(screen.getByText('Henüz gösterilecek veri yok')).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('beklenmeyen yanıt biçimi hata durumu gösterir', async () => {
    vi.stubGlobal('fetch', vi.fn(() => okResponse({ period: 4 })));
    render(<ScorecardPage />);

    expect(await screen.findByRole('alert')).toHaveTextContent('Karne yüklenemedi');
  });

  it('Tab sırası hata durumunda: Karne bağlantısından sonra Tekrar dene (AC-8)', async () => {
    vi.stubGlobal('fetch', vi.fn(() => Promise.resolve(new Response('{}', { status: 500 }))));
    const user = userEvent.setup();
    render(<ScorecardPage />);
    await screen.findByRole('alert');

    await user.tab();
    expect(screen.getByRole('link', { name: 'Karne' })).toHaveFocus();
    await user.tab();
    expect(screen.getByRole('link', { name: 'Teklif Hattı' })).toHaveFocus(); // spec 0004 AC-14: a link now
    await user.tab();
    expect(screen.getByRole('link', { name: 'İşler ve Gelir' })).toHaveFocus(); // spec 0006 AC-16: a link now
    await user.tab();
    expect(screen.getByRole('link', { name: 'Ayarlar' })).toHaveFocus(); // spec 0003 Req 7: Sahip's Ayarlar is a link
    await user.tab();
    expect(screen.getByRole('button', { name: 'Çıkış' })).toHaveFocus(); // spec 0002: the top bar
    await user.tab();
    expect(screen.getByRole('button', { name: 'Tekrar dene' })).toHaveFocus();
  });

  it('kurum adı oturumun kurumundan (spec 0002, AC-10)', async () => {
    vi.stubGlobal('fetch', vi.fn(() => okResponse(emptyScorecard)));
    render(<ScorecardPage />);

    await screen.findByText('Karne — 2026 Q4');
    expect(screen.getByRole('main')).toHaveTextContent('Boreas Mühendislik');
  });
});
