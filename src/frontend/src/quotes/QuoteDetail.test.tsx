import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { callsTo, deferred, json, problem, renderWithAuth, type Route } from '../test/auth';
import { bodyOf, draftDetail, refusedFields, sentDetail, vegaDetail } from '../test/quotes';
import { QuoteDetail } from './QuoteDetail';
import type { QuoteDetail as Quote } from './quotesApi';

const SEND = 'Gönderildi olarak işaretle';

function show(quote: Quote, routes: Record<string, Route> = {}) {
  const onChanged = vi.fn();
  const view = renderWithAuth(<QuoteDetail id={quote.id} onChanged={onChanged} />, {
    routes: { [`/api/quotes/${quote.id}`]: () => json(200, quote), ...routes },
  });
  return { ...view, onChanged };
}
const panel = () => screen.findByRole('region', { name: 'Teklif ayrıntısı' });
const buttons = (region: HTMLElement) =>
  [...within(region).queryAllByRole('link'), ...within(region).queryAllByRole('button')].map((element) => element.textContent);

describe('QuoteDetail (spec 0004)', () => {
  it('ayrıntı ve revizyon geçmişi: en yeni önce, hepsi görünür (AC-14)', async () => {
    show(vegaDetail);

    const region = await panel();
    expect(region).toHaveTextContent('TKF-2026-041 · R2');
    expect(within(region).getAllByRole('definition').map((value) => value.textContent)).toEqual([
      'Vega Lojistik', '₺395.000,50 (KDV hariç)', 'Revizyonda', '28.12.2026', 'Derya Akın',
    ]);
    const history = screen.getByRole('region', { name: 'Revizyon geçmişi' });
    expect(within(history).getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'R2₺395.000,50 · Ödeme 3 taksite bölündü28.11.2026 · geçerlilik 28.12.2026',
      'R1₺420.000 · Kapsamdan saha eğitimi çıktı21.11.2026 · geçerlilik 21.12.2026',
      'R0₺450.000 · Kapsam notu yok12.11.2026 · geçerlilik 12.12.2026',
    ]);
  });

  it.each([
    ['TASLAK', draftDetail, ['Düzenle', SEND], true],
    ['GÖNDERİLDİ', sentDetail, ['Revizyon ekle'], false],
    ['REVİZYONDA', vegaDetail, ['Revizyon ekle', SEND], true],
    ['Finans', { ...vegaDetail, actions: [] }, [], false],
  ] as const)('düğmeler: %s', async (_, quote, expected, hint) => {
    show(quote as Quote);

    expect(buttons(await panel())).toEqual(expected);
    expect(screen.queryByText('Bu işlem yalnız durumu değiştirir, müşteriye e-posta gitmez.') !== null).toBe(hint);
  });

  it('süresi dolmuş: geçerlilik yanında yazar', async () => {
    show({ ...sentDetail, expired: true });

    expect(await panel()).toHaveTextContent('28.12.2026 — süresi doldu');
  });

  it('gönder: yalnız klavye; tek istek, güncel hal okunur, odak ayrıntıda (AC-15)', async () => {
    const user = userEvent.setup();
    const reads = [vegaDetail, sentDetail];
    const { fetchMock, onChanged } = show(vegaDetail, {
      '/api/quotes/q-41': () => json(200, reads.shift()),
      '/api/quotes/q-41/send': () => json(200, { id: 'q-41', number: 'TKF-2026-041', version: 6 }),
    });
    await panel();

    await user.tab();
    await user.tab();
    expect(screen.getByRole('button', { name: SEND })).toHaveFocus();
    await user.keyboard('{Enter}');

    await waitFor(() => expect(screen.queryByRole('button', { name: SEND })).toBeNull());
    expect(await panel()).toHaveTextContent('Gönderildi');
    expect(screen.getByRole('heading', { level: 2 })).toHaveFocus();
    expect(callsTo(fetchMock, '/api/quotes/q-41/send').map(([, init]) => bodyOf(init))).toEqual([{ version: 5 }]);
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it('gönderirken düğme kapalı, çift tıklama tek istek', async () => {
    const user = userEvent.setup();
    const { fetchMock } = show(vegaDetail, { '/api/quotes/q-41/send': () => deferred<Response>().promise });

    await user.dblClick(within(await panel()).getByRole('button', { name: SEND }));

    expect(screen.getByRole('button', { name: 'Kaydediliyor…' })).toBeDisabled();
    expect(callsTo(fetchMock, '/api/quotes/q-41/send')).toHaveLength(1);
  });

  it.each([
    ['taslak', draftDetail, 'Geçerlilik tarihi geçmiş. Önce taslağı düzenleyip tarihi güncelleyin.'],
    ['revizyonda', vegaDetail, 'Geçerlilik tarihi geçmiş. Önce yeni bir revizyonla tarihi güncelleyin.'],
  ])('süresi dolmuş gönderilemez, ne yapılacağı yazar (%s; Req 5)', async (_, quote, message) => {
    const user = userEvent.setup();
    show(quote, { [`/api/quotes/${quote.id}/send`]: () => refusedFields({ validUntil: 'past' }) });

    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    expect(await screen.findByRole('alert')).toHaveTextContent(message);
  });

  it('gönderme ulaşılamazsa söyler, düğme yeniden açılır', async () => {
    const user = userEvent.setup();
    show(vegaDetail, { '/api/quotes/q-41/send': () => problem(503, 'urn:scorecard:unavailable') });

    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif işaretlenemedi. Birazdan tekrar deneyin.');
    expect(screen.getByRole('button', { name: SEND })).toBeEnabled();
  });

  it.each(['urn:scorecard:quotes:stale', 'urn:scorecard:quotes:invalid-state'])('çakışma → Güncel hali yükle (%s; AC-12)', async (type) => {
    const user = userEvent.setup();
    const reads = [vegaDetail, sentDetail];
    const { onChanged } = show(vegaDetail, {
      '/api/quotes/q-41': () => json(200, reads.shift()),
      '/api/quotes/q-41/send': () => problem(409, type),
    });

    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    const alert = await screen.findByRole('alert');
    expect(alert).toHaveTextContent('Teklif bu arada değişti. Değişikliğiniz kaydedilmedi; güncel hali yükleyip tekrar deneyin.');

    await user.click(within(alert).getByRole('button', { name: 'Güncel hali yükle' }));
    await waitFor(() => expect(screen.queryByRole('button', { name: SEND })).toBeNull());
    expect(screen.queryByRole('alert')).toBeNull();
    expect(onChanged).toHaveBeenCalledTimes(1);
  });

  it('güncel hal okunurken düğmeler kapalı; eski tutarla revizyon formu açılamaz (AC-12; review round 1, M-1)', async () => {
    const user = userEvent.setup();
    const second = deferred<Response>();
    const reads = [json(200, vegaDetail), second.promise];
    show(vegaDetail, {
      '/api/quotes/q-41': () => reads.shift()!,
      '/api/quotes/q-41/send': () => problem(409, 'urn:scorecard:quotes:stale'),
    });
    await user.click(within(await panel()).getByRole('button', { name: SEND }));
    await user.click(await screen.findByRole('button', { name: 'Güncel hali yükle' }));

    expect(screen.getByRole('button', { name: SEND })).toBeDisabled();
    expect(screen.getByRole('status')).toHaveTextContent('Teklif yükleniyor…');
    await user.click(screen.getByRole('button', { name: 'Revizyon ekle' }));
    expect(screen.queryByRole('region', { name: 'Revizyon ekle' })).toBeNull();

    second.resolve(json(200, { ...vegaDetail, version: 6, revisions: [{ ...vegaDetail.revisions[0]!, number: 3, amount: '410000.00' }, ...vegaDetail.revisions] }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Revizyon ekle' })).toBeEnabled());
    expect(screen.queryByRole('status')).toBeNull();
    await user.click(screen.getByRole('button', { name: 'Revizyon ekle' }));
    expect(screen.getByLabelText('Tutar (₺, KDV hariç)')).toHaveValue('410.000');
  });

  it('gönderirken ekrandan ayrılınca da liste tazelenir (review round 1, L-1)', async () => {
    const user = userEvent.setup();
    const answer = deferred<Response>();
    const { onChanged, unmount } = show(vegaDetail, { '/api/quotes/q-41/send': () => answer.promise });
    await user.click(within(await panel()).getByRole('button', { name: SEND }));

    unmount();
    answer.resolve(json(200, { id: 'q-41', number: 'TKF-2026-041', version: 6 }));

    await waitFor(() => expect(onChanged).toHaveBeenCalledTimes(1));
  });

  it('hata → Tekrar dene', async () => {
    const user = userEvent.setup();
    const answers = [problem(500, 'x'), json(200, vegaDetail)];
    show(vegaDetail, { '/api/quotes/q-41': () => answers.shift()! });

    expect(await screen.findByRole('alert')).toHaveTextContent('Teklif yüklenemedi');
    await user.click(screen.getByRole('button', { name: 'Tekrar dene' }));
    expect(await panel()).toBeInTheDocument();
  });
});
